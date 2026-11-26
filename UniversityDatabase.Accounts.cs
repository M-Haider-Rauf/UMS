using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace UniversityManagementSystem;

internal enum UserRole { Admin, Teacher, Student }
internal sealed record SignedInUser(string Username, UserRole Role);
internal sealed record AccountProfile(
    UserRole Role, long Id, string Number, string Name, bool Archived, string? Username, bool Enabled,
    DateTimeOffset? CodeExpiresAt, bool IsResetCode);
internal sealed record IssuedAccountCode(string Value, DateTimeOffset ExpiresAt, bool IsReset);

internal sealed partial class UniversityDatabase
{
    private sealed record Session(long AccountId, SignedInUser User, long? ProfileId, long Version);
    private Session? _session;

    private const string ActiveAccount = """
        A.Enabled=1 AND
        (A.Role='Admin'
         OR EXISTS(SELECT 1 FROM Student S WHERE S.Id=A.StudentId AND S.IsArchived=0)
         OR EXISTS(SELECT 1 FROM Faculty F WHERE F.Id=A.FacultyId AND F.IsArchived=0))
        """;

    private static void MigrateAccounts(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE Account (
                Id INTEGER PRIMARY KEY AUTOINCREMENT, Role TEXT NOT NULL,
                Username TEXT NOT NULL COLLATE NOCASE UNIQUE, Salt BLOB NOT NULL, PasswordHash BLOB NOT NULL,
                StudentId INTEGER UNIQUE REFERENCES Student(Id) ON DELETE CASCADE,
                FacultyId INTEGER UNIQUE REFERENCES Faculty(Id) ON DELETE CASCADE,
                Enabled INTEGER NOT NULL DEFAULT 1 CHECK(Enabled IN (0,1)),
                Version INTEGER NOT NULL DEFAULT 0,
                CHECK((Role='Admin' AND StudentId IS NULL AND FacultyId IS NULL AND Enabled=1)
                   OR (Role='Student' AND StudentId IS NOT NULL AND FacultyId IS NULL)
                   OR (Role='Teacher' AND StudentId IS NULL AND FacultyId IS NOT NULL))
            );
            CREATE UNIQUE INDEX IX_Account_SingleAdmin ON Account(Role) WHERE Role='Admin';
            CREATE TABLE AccountCode (
                Digest BLOB PRIMARY KEY NOT NULL,
                StudentId INTEGER UNIQUE REFERENCES Student(Id) ON DELETE CASCADE,
                FacultyId INTEGER UNIQUE REFERENCES Faculty(Id) ON DELETE CASCADE,
                ExpiresAt INTEGER NOT NULL,
                IsReset INTEGER NOT NULL CHECK(IsReset IN (0,1)),
                CHECK((StudentId IS NULL) <> (FacultyId IS NULL))
            );
            INSERT INTO Account(Role,Username,Salt,PasswordHash)
                SELECT 'Admin',Username,Salt,PasswordHash FROM Administrator;
            DROP TABLE Administrator;
            INSERT INTO SchemaVersion(Version) VALUES (2);
            """;
        command.ExecuteNonQuery();
    }

    public bool NeedsSetup
    {
        get
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT NOT EXISTS(SELECT 1 FROM Account WHERE Role='Admin')";
            return (long)command.ExecuteScalar()! == 1;
        }
    }

    public void CreateAdministrator(string username, string password, string currency)
    {
        username = ValidateUsername(username);
        ValidatePassword(password);
        ValidateCurrency(currency);

        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO Account(Role,Username,Salt,PasswordHash)
            SELECT 'Admin',$username,$salt,$hash WHERE NOT EXISTS(SELECT 1 FROM Account WHERE Role='Admin')
            """;
        command.Parameters.AddWithValue("$username", username);
        BindPassword(command, password);
        if (command.ExecuteNonQuery() == 0)
            throw new InvalidOperationException("The administrator account already exists.");
        SetSetting(connection, transaction, "Currency", currency.Trim().ToUpperInvariant());
        transaction.Commit();
    }

    public SignedInUser? SignIn(string username, string password)
    {
        SignOut();
        if (password.Length > 256)
            return null;

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT A.Id,A.Username,A.Role,coalesce(A.StudentId,A.FacultyId),A.Version,A.Salt,A.PasswordHash
            FROM Account A WHERE A.Username=$username AND {ActiveAccount}
            """;
        command.Parameters.AddWithValue("$username", username.Trim());
        using var reader = command.ExecuteReader();
        if (!reader.Read() || !PasswordMatches(password, reader, 5))
            return null;

        var user = new SignedInUser(reader.GetString(1), Enum.Parse<UserRole>(reader.GetString(2)));
        _session = new Session(reader.GetInt64(0), user, reader.IsDBNull(3) ? null : reader.GetInt64(3), reader.GetInt64(4));
        return user;
    }

    public void SignOut() => _session = null;

    public void CheckSession()
    {
        using var connection = Open();
        RequireSession(connection);
    }

    public void ChangePassword(string currentPassword, string newPassword)
    {
        ValidatePassword(newPassword);
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        var session = RequireSession(connection, transaction);
        using var read = connection.CreateCommand();
        read.Transaction = transaction;
        read.CommandText = "SELECT Salt,PasswordHash FROM Account WHERE Id=$id";
        read.Parameters.AddWithValue("$id", session.AccountId);
        using (var reader = read.ExecuteReader())
        {
            if (!reader.Read() || !PasswordMatches(currentPassword, reader, 0))
                throw new InvalidOperationException("The current password is incorrect.");
        }

        using var update = connection.CreateCommand();
        update.Transaction = transaction;
        update.CommandText = "UPDATE Account SET Salt=$salt,PasswordHash=$hash,Version=Version+1 WHERE Id=$id";
        update.Parameters.AddWithValue("$id", session.AccountId);
        BindPassword(update, newPassword);
        update.ExecuteNonQuery();
        if (session.ProfileId is { } profileId)
        {
            var (_, column) = ProfileMapping(session.User.Role);
            DeleteAccountCode(connection, transaction, column, profileId);
        }
        transaction.Commit();
        _session = session with { Version = session.Version + 1 };
    }

    public IReadOnlyList<AccountProfile> ListAccountProfiles(string search)
    {
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        command.CommandText = """
            WITH Profiles AS (
                SELECT 'Student' AS Role,S.Id,S.StudentNumber AS Number,S.FirstName || ' ' || S.LastName AS Name,
                       S.IsArchived,A.Username,coalesce(A.Enabled,0) AS Enabled,C.ExpiresAt,coalesce(C.IsReset,0) AS IsReset
                FROM Student S LEFT JOIN Account A ON A.StudentId=S.Id LEFT JOIN AccountCode C ON C.StudentId=S.Id
                UNION ALL
                SELECT 'Teacher',F.Id,F.FacultyNumber,F.FirstName || ' ' || F.LastName,
                       F.IsArchived,A.Username,coalesce(A.Enabled,0),C.ExpiresAt,coalesce(C.IsReset,0)
                FROM Faculty F LEFT JOIN Account A ON A.FacultyId=F.Id LEFT JOIN AccountCode C ON C.FacultyId=F.Id
            )
            SELECT Role,Id,Number,Name,IsArchived,Username,Enabled,ExpiresAt,IsReset FROM Profiles
            WHERE Role || ' ' || Number || ' ' || Name || ' ' || coalesce(Username,'') LIKE $pattern
            ORDER BY IsArchived,Role,Name COLLATE NOCASE,Id
            """;
        command.Parameters.AddWithValue("$pattern", $"%{search.Trim()}%");
        using var reader = command.ExecuteReader();
        var profiles = new List<AccountProfile>();
        while (reader.Read())
        {
            profiles.Add(new AccountProfile(Enum.Parse<UserRole>(reader.GetString(0)), reader.GetInt64(1),
                reader.GetString(2), reader.GetString(3), reader.GetBoolean(4),
                reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetBoolean(6),
                reader.IsDBNull(7) ? null : DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(7)), reader.GetBoolean(8)));
        }
        return profiles;
    }

    public IssuedAccountCode IssueAccountCode(UserRole role, long profileId)
    {
        var (table, column) = ProfileMapping(role);
        using var connection = OpenAdmin();
        using var transaction = connection.BeginTransaction();
        RequireActiveProfile(connection, transaction, table, profileId);

        using var account = connection.CreateCommand();
        account.Transaction = transaction;
        account.CommandText = $"SELECT Enabled FROM Account WHERE {column}=$id";
        account.Parameters.AddWithValue("$id", profileId);
        var enabled = (long?)account.ExecuteScalar();
        if (enabled == 0)
            throw new InvalidOperationException("Enable this account before issuing a password reset code.");

        var token = RandomNumberGenerator.GetBytes(16);
        var expiresAt = DateTimeOffset.UtcNow.AddDays(7);
        using var issue = connection.CreateCommand();
        issue.Transaction = transaction;
        issue.CommandText = $"""
            INSERT INTO AccountCode(Digest,{column},ExpiresAt,IsReset) VALUES($digest,$id,$expires,$reset)
            ON CONFLICT({column}) DO UPDATE SET Digest=excluded.Digest,ExpiresAt=excluded.ExpiresAt,IsReset=excluded.IsReset
            """;
        issue.Parameters.AddWithValue("$digest", SHA256.HashData(token));
        issue.Parameters.AddWithValue("$id", profileId);
        issue.Parameters.AddWithValue("$expires", expiresAt.ToUnixTimeSeconds());
        issue.Parameters.AddWithValue("$reset", enabled is not null);
        issue.ExecuteNonQuery();
        transaction.Commit();
        return new IssuedAccountCode(Convert.ToHexString(token), expiresAt, enabled is not null);
    }

    public void RevokeAccountCode(UserRole role, long profileId)
    {
        var (_, column) = ProfileMapping(role);
        using var connection = OpenAdmin();
        DeleteAccountCode(connection, null, column, profileId);
    }

    public void SetAccountEnabled(UserRole role, long profileId, bool enabled)
    {
        var (table, column) = ProfileMapping(role);
        using var connection = OpenAdmin();
        using var transaction = connection.BeginTransaction();
        if (enabled)
            RequireActiveProfile(connection, transaction, table, profileId);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"UPDATE Account SET Enabled=$enabled,Version=Version+1 WHERE {column}=$id AND Enabled<>$enabled";
        command.Parameters.AddWithValue("$enabled", enabled);
        command.Parameters.AddWithValue("$id", profileId);
        if (command.ExecuteNonQuery() == 0)
            throw new InvalidOperationException("The account is missing or its status has already changed.");
        if (!enabled)
            DeleteAccountCode(connection, transaction, column, profileId);
        transaction.Commit();
    }

    public void RedeemAccountCode(string code, string username, string password)
    {
        username = ValidateUsername(username);
        ValidatePassword(password);
        code = code.Trim();
        if (code.Length != 32 || !code.All(char.IsAsciiHexDigit))
            throw InvalidCode();

        var digest = SHA256.HashData(Convert.FromHexString(code));
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var find = connection.CreateCommand();
        find.Transaction = transaction;
        find.CommandText = """
            SELECT StudentId,FacultyId,IsReset FROM AccountCode WHERE Digest=$digest AND ExpiresAt>$now
            """;
        find.Parameters.AddWithValue("$digest", digest);
        find.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        UserRole role;
        long profileId;
        bool reset;
        using (var reader = find.ExecuteReader())
        {
            if (!reader.Read())
                throw InvalidCode();
            role = reader.IsDBNull(0) ? UserRole.Teacher : UserRole.Student;
            profileId = reader.GetInt64(role == UserRole.Student ? 0 : 1);
            reset = reader.GetBoolean(2);
        }
        var (table, column) = ProfileMapping(role);
        RequireActiveProfile(connection, transaction, table, profileId);

        using var write = connection.CreateCommand();
        write.Transaction = transaction;
        write.CommandText = reset
            ? $"UPDATE Account SET Salt=$salt,PasswordHash=$hash,Version=Version+1 WHERE {column}=$id AND Username=$username AND Enabled=1"
            : $"INSERT INTO Account(Role,Username,Salt,PasswordHash,{column}) VALUES($role,$username,$salt,$hash,$id)";
        write.Parameters.AddWithValue("$username", username);
        write.Parameters.AddWithValue("$id", profileId);
        if (!reset)
            write.Parameters.AddWithValue("$role", role.ToString());
        BindPassword(write, password);
        try
        {
            if (write.ExecuteNonQuery() == 0)
                throw new InvalidOperationException("Enter your existing username to reset the password.");
        }
        catch (SqliteException exception) when (!reset && exception.SqliteExtendedErrorCode == 2067)
        {
            throw new InvalidOperationException("This username or profile is already linked to an account.", exception);
        }
        DeleteAccountCode(connection, transaction, column, profileId);
        transaction.Commit();
    }

    private SqliteConnection OpenAdmin()
    {
        var connection = Open();
        try
        {
            RequireSession(connection, role: UserRole.Admin);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private Session RequireSession(SqliteConnection connection, SqliteTransaction? transaction = null, UserRole? role = null)
    {
        var session = _session ?? throw new UnauthorizedAccessException("Sign in to continue.");
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT 1 FROM Account A WHERE A.Id=$id AND A.Version=$version AND {ActiveAccount}";
        command.Parameters.AddWithValue("$id", session.AccountId);
        command.Parameters.AddWithValue("$version", session.Version);
        if (command.ExecuteScalar() is null)
            throw new UnauthorizedAccessException("Your session has ended. Sign in again to continue.");
        if (role is not null && session.User.Role != role)
            throw new UnauthorizedAccessException("Your account does not have access to this action.");
        return session;
    }

    private static (string Table, string Column) ProfileMapping(UserRole role) => role switch
    {
        UserRole.Teacher => ("Faculty", "FacultyId"),
        UserRole.Student => ("Student", "StudentId"),
        _ => throw new InvalidOperationException("Choose a teacher or student record.")
    };

    private static void RequireActiveProfile(SqliteConnection connection, SqliteTransaction transaction, string table, long id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT 1 FROM {table} WHERE Id=$id AND IsArchived=0";
        command.Parameters.AddWithValue("$id", id);
        if (command.ExecuteScalar() is null)
            throw new InvalidOperationException("This faculty or student record is unavailable.");
    }

    private static void DisableProfileLogin(SqliteConnection connection, SqliteTransaction transaction, string column, long id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"UPDATE Account SET Enabled=0,Version=Version+1 WHERE {column}=$id";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
        DeleteAccountCode(connection, transaction, column, id);
    }

    private static void DeleteAccountCode(SqliteConnection connection, SqliteTransaction? transaction, string column, long id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"DELETE FROM AccountCode WHERE {column}=$id";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    private static string ValidateUsername(string username)
    {
        username = username.Trim();
        if (username.Length is < 3 or > 64)
            throw new InvalidOperationException("Use a username between 3 and 64 characters.");
        return username;
    }

    private static void BindPassword(SqliteCommand command, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        command.Parameters.AddWithValue("$salt", salt);
        command.Parameters.AddWithValue("$hash", HashPassword(password, salt));
    }

    private static bool PasswordMatches(string password, SqliteDataReader reader, int saltColumn) =>
        password.Length <= 256 && CryptographicOperations.FixedTimeEquals(
            HashPassword(password, (byte[])reader[saltColumn]), (byte[])reader[saltColumn + 1]);

    private static InvalidOperationException InvalidCode() =>
        new("This code is invalid, expired, or already used. Ask the administrator for a new code.");
}
