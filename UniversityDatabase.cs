using System.Data;
using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace UniversityManagementSystem;

internal sealed record AttendanceEntry(long StudentId, string StudentNumber, string StudentName, string Status);
internal sealed record AttendanceSummaryEntry(string StudentNumber, string StudentName, int Present, int Late, int Absent, int Excused, string Rate);
internal sealed record ExamEntry(long Id, string Name, string ExamDate, decimal MaximumMark);
internal sealed record ResultEntry(string StudentNumber, string StudentName, string MarkSummary, string Percentage, string Grade, bool IsPending);
internal sealed record LedgerRow(long Id, IReadOnlyList<string> Values, bool CanPay, bool CanVoid);

internal sealed partial class UniversityDatabase : IDisposable
{
    private const int PasswordIterations = 210_000;
    private const int CurrentSchemaVersion = 2;
    private readonly string _connectionString;

    public UniversityDatabase()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "UniversityManagementSystem");
        Directory.CreateDirectory(folder);
        DatabasePath = Path.Combine(folder, "university.db");
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            ForeignKeys = true,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            DefaultTimeout = 15
        };
        _connectionString = builder.ToString();
        InitializeSchema();
    }

    public string DatabasePath { get; }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA busy_timeout=15000;";
        command.ExecuteNonQuery();
        return connection;
    }

    private void InitializeSchema()
    {
        using var connection = Open();
        using (var journal = connection.CreateCommand())
        {
            journal.CommandText = "PRAGMA journal_mode=WAL";
            journal.ExecuteNonQuery();
        }
        using var transaction = connection.BeginTransaction();
        using (var versionTable = connection.CreateCommand())
        {
            versionTable.Transaction = transaction;
            versionTable.CommandText = "CREATE TABLE IF NOT EXISTS SchemaVersion (Version INTEGER PRIMARY KEY)";
            versionTable.ExecuteNonQuery();
        }
        int schemaVersion;
        using (var versionQuery = connection.CreateCommand())
        {
            versionQuery.Transaction = transaction;
            versionQuery.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaVersion";
            schemaVersion = Convert.ToInt32(versionQuery.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
        if (schemaVersion > CurrentSchemaVersion)
            throw new InvalidOperationException($"This database uses schema version {schemaVersion}, which is newer than this app supports.");
        if (schemaVersion == CurrentSchemaVersion)
        {
            transaction.Commit();
            return;
        }
        if (schemaVersion == 0)
            CreateBaseSchema(connection, transaction);
        MigrateAccounts(connection, transaction);
        transaction.Commit();
    }

    private static void CreateBaseSchema(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Administrator (
                Id INTEGER PRIMARY KEY CHECK(Id=1), Username TEXT NOT NULL COLLATE NOCASE UNIQUE,
                Salt BLOB NOT NULL, PasswordHash BLOB NOT NULL
            );
            CREATE TABLE IF NOT EXISTS Setting (
                Key TEXT PRIMARY KEY, Value TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS Department (
                Id INTEGER PRIMARY KEY, Code TEXT NOT NULL COLLATE NOCASE UNIQUE,
                Name TEXT NOT NULL, Description TEXT, IsArchived INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS Program (
                Id INTEGER PRIMARY KEY, DepartmentId INTEGER NOT NULL REFERENCES Department(Id),
                Code TEXT NOT NULL COLLATE NOCASE UNIQUE, Name TEXT NOT NULL,
                DegreeLevel TEXT NOT NULL, DurationYears INTEGER NOT NULL CHECK(DurationYears > 0),
                IsArchived INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS Course (
                Id INTEGER PRIMARY KEY, DepartmentId INTEGER NOT NULL REFERENCES Department(Id),
                Code TEXT NOT NULL COLLATE NOCASE UNIQUE, Name TEXT NOT NULL,
                CreditHours INTEGER NOT NULL CHECK(CreditHours > 0), IsArchived INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS Term (
                Id INTEGER PRIMARY KEY, Name TEXT NOT NULL UNIQUE, StartDate TEXT NOT NULL,
                EndDate TEXT NOT NULL CHECK(EndDate >= StartDate), Status TEXT NOT NULL
                CHECK(Status IN ('Active','Upcoming','Completed')), IsArchived INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS Student (
                Id INTEGER PRIMARY KEY, StudentNumber TEXT NOT NULL COLLATE NOCASE UNIQUE,
                FirstName TEXT NOT NULL, LastName TEXT NOT NULL, Email TEXT NOT NULL,
                Phone TEXT, IsArchived INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS Faculty (
                Id INTEGER PRIMARY KEY, FacultyNumber TEXT NOT NULL COLLATE NOCASE UNIQUE,
                FirstName TEXT NOT NULL, LastName TEXT NOT NULL, Email TEXT NOT NULL,
                Phone TEXT, DepartmentId INTEGER NOT NULL REFERENCES Department(Id),
                JobTitle TEXT NOT NULL, IsArchived INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS CourseOffering (
                Id INTEGER PRIMARY KEY, CourseId INTEGER NOT NULL REFERENCES Course(Id),
                TermId INTEGER NOT NULL REFERENCES Term(Id), FacultyId INTEGER REFERENCES Faculty(Id),
                IsArchived INTEGER NOT NULL DEFAULT 0, UNIQUE(CourseId,TermId)
            );
            CREATE TABLE IF NOT EXISTS ProgramEnrollment (
                Id INTEGER PRIMARY KEY, StudentId INTEGER NOT NULL REFERENCES Student(Id),
                TermId INTEGER NOT NULL REFERENCES Term(Id), ProgramId INTEGER NOT NULL REFERENCES Program(Id),
                UNIQUE(StudentId,TermId)
            );
            CREATE TABLE IF NOT EXISTS CourseEnrollment (
                Id INTEGER PRIMARY KEY, StudentId INTEGER NOT NULL REFERENCES Student(Id),
                CourseOfferingId INTEGER NOT NULL REFERENCES CourseOffering(Id), EnrolledAt TEXT NOT NULL,
                UNIQUE(StudentId,CourseOfferingId)
            );
            CREATE TABLE IF NOT EXISTS TuitionCharge (
                Id INTEGER PRIMARY KEY, StudentId INTEGER NOT NULL REFERENCES Student(Id),
                TermId INTEGER NOT NULL REFERENCES Term(Id), AmountMinor INTEGER NOT NULL CHECK(AmountMinor > 0),
                DueDate TEXT NOT NULL, Description TEXT NOT NULL,
                UNIQUE(StudentId,TermId)
            );
            CREATE TABLE IF NOT EXISTS TuitionPayment (
                Id INTEGER PRIMARY KEY, TuitionChargeId INTEGER NOT NULL REFERENCES TuitionCharge(Id),
                AmountMinor INTEGER NOT NULL CHECK(AmountMinor > 0), PaidAt TEXT NOT NULL,
                Method TEXT NOT NULL, Reference TEXT, Status TEXT NOT NULL DEFAULT 'Paid'
                CHECK(Status IN ('Paid','Voided')), VoidReason TEXT
            );
            CREATE TABLE IF NOT EXISTS FacultySalary (
                Id INTEGER PRIMARY KEY, FacultyId INTEGER NOT NULL REFERENCES Faculty(Id),
                Month TEXT NOT NULL, AmountMinor INTEGER NOT NULL CHECK(AmountMinor > 0),
                UNIQUE(FacultyId,Month)
            );
            CREATE TABLE IF NOT EXISTS SalaryPayment (
                Id INTEGER PRIMARY KEY, SalaryId INTEGER NOT NULL REFERENCES FacultySalary(Id),
                AmountMinor INTEGER NOT NULL CHECK(AmountMinor > 0), PaidAt TEXT NOT NULL,
                Method TEXT NOT NULL, Reference TEXT, Status TEXT NOT NULL DEFAULT 'Paid'
                CHECK(Status IN ('Paid','Voided')), VoidReason TEXT
            );
            CREATE TABLE IF NOT EXISTS Attendance (
                Id INTEGER PRIMARY KEY, StudentId INTEGER NOT NULL, CourseOfferingId INTEGER NOT NULL
                    REFERENCES CourseOffering(Id), AttendanceDate TEXT NOT NULL,
                Status TEXT NOT NULL CHECK(Status IN ('Present','Late','Absent','Excused')),
                UNIQUE(StudentId,CourseOfferingId,AttendanceDate),
                FOREIGN KEY(StudentId,CourseOfferingId) REFERENCES CourseEnrollment(StudentId,CourseOfferingId)
            );
            CREATE TABLE IF NOT EXISTS Exam (
                Id INTEGER PRIMARY KEY, CourseOfferingId INTEGER NOT NULL REFERENCES CourseOffering(Id),
                Name TEXT NOT NULL, ExamDate TEXT NOT NULL, MaximumMark REAL NOT NULL CHECK(MaximumMark > 0),
                UNIQUE(CourseOfferingId,Name)
            );
            CREATE TABLE IF NOT EXISTS Mark (
                Id INTEGER PRIMARY KEY, ExamId INTEGER NOT NULL REFERENCES Exam(Id),
                StudentId INTEGER NOT NULL REFERENCES Student(Id), Mark REAL NOT NULL CHECK(Mark >= 0),
                UNIQUE(ExamId,StudentId)
            );
            CREATE INDEX IF NOT EXISTS IX_CourseEnrollment_Offering ON CourseEnrollment(CourseOfferingId);
            CREATE INDEX IF NOT EXISTS IX_Attendance_OfferingDate ON Attendance(CourseOfferingId,AttendanceDate);
            CREATE INDEX IF NOT EXISTS IX_Exam_Offering ON Exam(CourseOfferingId);
            CREATE INDEX IF NOT EXISTS IX_TuitionPayment_Charge ON TuitionPayment(TuitionChargeId);
            CREATE INDEX IF NOT EXISTS IX_SalaryPayment_Salary ON SalaryPayment(SalaryId);
            INSERT INTO SchemaVersion(Version) VALUES (1);
            """;
        command.ExecuteNonQuery();
    }

    public string Currency => GetSetting("Currency") ?? "PKR";

    public void ChangeCurrency(string currency)
    {
        ValidateCurrency(currency);
        using var connection = OpenAdmin();
        using var transaction = connection.BeginTransaction();
        using (var history = connection.CreateCommand())
        {
            history.Transaction = transaction;
            history.CommandText = "SELECT (SELECT COUNT(*) FROM TuitionCharge) + (SELECT COUNT(*) FROM FacultySalary)";
            if (Convert.ToInt64(history.ExecuteScalar(), CultureInfo.InvariantCulture) > 0)
                throw new InvalidOperationException("Currency cannot be changed after fee or salary records have been added, because existing amounts use the current currency.");
        }
        SetSetting(connection, transaction, "Currency", currency.Trim().ToUpperInvariant());
        transaction.Commit();
    }

    private string? GetSetting(string key)
    {
        using var connection = Open();
        RequireSession(connection);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM Setting WHERE Key=$key";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string;
    }

    private static void SetSetting(SqliteConnection connection, SqliteTransaction transaction, string key, string value)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO Setting(Key,Value) VALUES($key,$value) ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<Choice> GetChoices(string? sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
            return [];
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var choices = new List<Choice>();
        while (reader.Read())
            choices.Add(new Choice(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture) ?? string.Empty, reader.GetString(1)));
        return choices;
    }

    public IReadOnlyList<EntityRecord> ListEntity(EntityDefinition definition, string search, string archiveMode,
        long? departmentId = null, long? termId = null)
    {
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        var archivedClause = archiveMode switch
        {
            "Archived" => "T.IsArchived=1",
            "All records" => "1=1",
            _ => "T.IsArchived=0"
        };
        var departmentColumn = definition.Id switch
        {
            "faculty" or "programs" or "courses" => "T.DepartmentId",
            "offerings" => "C.DepartmentId",
            _ => null
        };
        var termColumn = definition.Id == "offerings" ? "T.TermId" : null;
        command.CommandText = $"SELECT T.Id,T.IsArchived,{definition.ProjectionSql} FROM {definition.FromSql} WHERE {archivedClause} " +
                              $"AND ($search='' OR {definition.SearchSql} LIKE $pattern COLLATE NOCASE) " +
                              (departmentColumn is null ? string.Empty : $"AND ($department IS NULL OR {departmentColumn}=$department) ") +
                              (termColumn is null ? string.Empty : $"AND ($term IS NULL OR {termColumn}=$term) ") +
                              $"ORDER BY {definition.SortSql} LIMIT 300";
        command.Parameters.AddWithValue("$search", search.Trim());
        command.Parameters.AddWithValue("$pattern", $"%{search.Trim()}%");
        if (departmentColumn is not null)
            command.Parameters.AddWithValue("$department", departmentId is null ? DBNull.Value : departmentId.Value);
        if (termColumn is not null)
            command.Parameters.AddWithValue("$term", termId is null ? DBNull.Value : termId.Value);
        using var reader = command.ExecuteReader();
        var result = new List<EntityRecord>();
        while (reader.Read())
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var index = 2; index < reader.FieldCount; index++)
                values[reader.GetName(index)] = reader.IsDBNull(index)
                    ? "—"
                    : Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture) ?? "—";
            values["State"] = reader.GetInt64(1) == 1 ? "Archived" : "Active";
            result.Add(new EntityRecord(reader.GetInt64(0), values, reader.GetInt64(1) == 1));
        }
        return result;
    }

    public IReadOnlyDictionary<string, string> GetEntity(EntityDefinition definition, long id)
    {
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {string.Join(',', definition.Fields.Select(x => x.Name))} FROM {definition.Table} WHERE Id=$id";
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
            throw new InvalidOperationException($"This {definition.Label.ToLowerInvariant()} record is no longer available.");
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < reader.FieldCount; index++)
            result[definition.Fields[index].Name] = reader.IsDBNull(index)
                ? string.Empty
                : Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture) ?? string.Empty;
        return result;
    }

    public void SaveEntity(EntityDefinition definition, long? id, IReadOnlyDictionary<string, string> fields)
    {
        var values = new List<(FieldDefinition Field, object Value)>();
        foreach (var field in definition.Fields)
        {
            var raw = fields.GetValueOrDefault(field.Name, string.Empty).Trim();
            if (field.Required && raw.Length == 0)
                throw new InvalidOperationException($"{field.Label} is required.");
            if (raw.Length == 0)
            {
                values.Add((field, DBNull.Value));
                continue;
            }

            object value = field.Kind switch
            {
                FieldKind.Select when long.TryParse(raw, CultureInfo.InvariantCulture, out var optionId) => optionId,
                FieldKind.Select => throw new InvalidOperationException($"Choose a valid {field.Label.ToLowerInvariant()} from the list."),
                FieldKind.TextSelect when GetChoices(field.OptionsSql).Any(choice => choice.Id == raw) => raw,
                FieldKind.TextSelect => throw new InvalidOperationException($"Choose a valid {field.Label.ToLowerInvariant()} from the list."),
                FieldKind.Integer when int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number > 0 => number,
                FieldKind.Integer => throw new InvalidOperationException($"{field.Label} must be a positive whole number."),
                FieldKind.Date => ParseDate(field.Label, raw),
                FieldKind.Email => ParseEmail(field.Label, raw),
                _ when raw.Length <= 200 => raw,
                _ => throw new InvalidOperationException($"{field.Label} must be 200 characters or fewer.")
            };
            values.Add((field, value));
        }

        var endDate = values.FirstOrDefault(x => x.Field.Name == "EndDate").Value as string;
        var startDate = values.FirstOrDefault(x => x.Field.Name == "StartDate").Value as string;
        if (startDate is not null && endDate is not null && string.CompareOrdinal(endDate, startDate) < 0)
            throw new InvalidOperationException("The end date must fall on or after the start date.");

        using var connection = OpenAdmin();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        if (id is null)
            command.CommandText = $"INSERT INTO {definition.Table}({string.Join(",", values.Select(x => x.Field.Name))}) " +
                                  $"VALUES({string.Join(",", values.Select(x => "$" + x.Field.Name))})";
        else
            command.CommandText = $"UPDATE {definition.Table} SET {string.Join(",", values.Select(x => $"{x.Field.Name}=${x.Field.Name}"))} WHERE Id=$id";
        foreach (var (field, value) in values)
            command.Parameters.AddWithValue("$" + field.Name, value);
        if (id is not null)
            command.Parameters.AddWithValue("$id", id.Value);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public void SetArchived(EntityDefinition definition, long id, bool archived)
    {
        using var connection = OpenAdmin();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"UPDATE {definition.Table} SET IsArchived=$archived WHERE Id=$id";
        command.Parameters.AddWithValue("$archived", archived ? 1 : 0);
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
        if (archived && definition.Table is "Student" or "Faculty")
        {
            var role = definition.Table == "Student" ? UserRole.Student : UserRole.Teacher;
            var (_, column) = ProfileMapping(role);
            DisableProfileLogin(connection, transaction, column, id);
        }
        transaction.Commit();
    }

    public void DeleteEntity(EntityDefinition definition, long id)
    {
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        command.CommandText = $"DELETE FROM {definition.Table} WHERE Id=$id";
        command.Parameters.AddWithValue("$id", id);
        if (command.ExecuteNonQuery() == 0)
            throw new InvalidOperationException("This record has already been deleted.");
    }

    public DashboardData GetDashboard(long termId = 0)
    {
        using var connection = OpenAdmin();
        var activeTerm = termId;
        if (activeTerm == 0)
        {
            using var term = connection.CreateCommand();
            term.CommandText = "SELECT Id FROM Term WHERE IsArchived=0 ORDER BY CASE Status WHEN 'Active' THEN 0 WHEN 'Upcoming' THEN 1 ELSE 2 END, StartDate DESC LIMIT 1";
            activeTerm = Convert.ToInt64(term.ExecuteScalar() ?? 0, CultureInfo.InvariantCulture);
        }

        int Count(string sql)
        {
            using var count = connection.CreateCommand();
            count.CommandText = sql;
            return Convert.ToInt32(count.ExecuteScalar() ?? 0, CultureInfo.InvariantCulture);
        }

        decimal Balance(string table, string payments, string foreignKey)
        {
            using var balance = connection.CreateCommand();
            balance.CommandText = $"SELECT ifnull(sum(max(0,D.AmountMinor-ifnull((SELECT sum(P.AmountMinor) FROM {payments} P WHERE P.{foreignKey}=D.Id AND P.Status='Paid'),0))),0) FROM {table} D";
            return MinorToMajor(Convert.ToInt64(balance.ExecuteScalar() ?? 0, CultureInfo.InvariantCulture));
        }

        var offerings = new List<DashboardOffering>();
        if (activeTerm != 0)
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT O.Id,C.Code,C.Name,ifnull(F.FirstName || ' ' || F.LastName,'Unassigned'),
                    (SELECT count(*) FROM CourseEnrollment CE WHERE CE.CourseOfferingId=O.Id),
                    (SELECT count(DISTINCT A.AttendanceDate) FROM Attendance A WHERE A.CourseOfferingId=O.Id),
                    (SELECT count(*) FROM Exam E JOIN Mark M ON M.ExamId=E.Id WHERE E.CourseOfferingId=O.Id),
                    (SELECT count(*) FROM Exam E WHERE E.CourseOfferingId=O.Id) *
                    (SELECT count(*) FROM CourseEnrollment CE WHERE CE.CourseOfferingId=O.Id)
                FROM CourseOffering O JOIN Course C ON C.Id=O.CourseId
                    LEFT JOIN Faculty F ON F.Id=O.FacultyId
                WHERE O.IsArchived=0 AND O.TermId=$term ORDER BY C.Code LIMIT 12
                """;
            command.Parameters.AddWithValue("$term", activeTerm);
            using var reader = command.ExecuteReader();
            while (reader.Read())
                offerings.Add(new DashboardOffering(
                    reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                    reader.GetInt32(4), reader.GetInt32(5), reader.GetInt32(6), reader.GetInt32(7)));
        }

        return new DashboardData(
            Count("SELECT count(*) FROM Student WHERE IsArchived=0"),
            Count("SELECT count(*) FROM Faculty WHERE IsArchived=0"),
            Count("SELECT count(*) FROM Course WHERE IsArchived=0"),
            Count("SELECT count(*) FROM Department WHERE IsArchived=0"),
            Balance("TuitionCharge", "TuitionPayment", "TuitionChargeId"),
            Balance("FacultySalary", "SalaryPayment", "SalaryId"), offerings);
    }

    public void EnrollStudent(long studentId, long termId, long programId, long offeringId)
    {
        using var connection = OpenAdmin();
        using var transaction = connection.BeginTransaction();
        using (var verify = connection.CreateCommand())
        {
            verify.Transaction = transaction;
            verify.CommandText = """
                SELECT count(*) FROM CourseOffering O JOIN Course C ON C.Id=O.CourseId
                JOIN Program P ON P.DepartmentId=C.DepartmentId
                WHERE O.Id=$offering AND O.TermId=$term AND P.Id=$program
                """;
            verify.Parameters.AddWithValue("$offering", offeringId);
            verify.Parameters.AddWithValue("$term", termId);
            verify.Parameters.AddWithValue("$program", programId);
            if (Convert.ToInt32(verify.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
                throw new InvalidOperationException("Choose a course offering in the selected term that belongs to the program's department.");
        }

        using (var enrollment = connection.CreateCommand())
        {
            enrollment.Transaction = transaction;
            enrollment.CommandText = "INSERT OR IGNORE INTO ProgramEnrollment(StudentId,TermId,ProgramId) VALUES($student,$term,$program)";
            enrollment.Parameters.AddWithValue("$student", studentId);
            enrollment.Parameters.AddWithValue("$term", termId);
            enrollment.Parameters.AddWithValue("$program", programId);
            enrollment.ExecuteNonQuery();
        }

        using (var check = connection.CreateCommand())
        {
            check.Transaction = transaction;
            check.CommandText = "SELECT ProgramId FROM ProgramEnrollment WHERE StudentId=$student AND TermId=$term";
            check.Parameters.AddWithValue("$student", studentId);
            check.Parameters.AddWithValue("$term", termId);
            if (Convert.ToInt64(check.ExecuteScalar() ?? 0, CultureInfo.InvariantCulture) != programId)
                throw new InvalidOperationException("This student is already enrolled in another program for this term.");
        }

        using (var enrollment = connection.CreateCommand())
        {
            enrollment.Transaction = transaction;
            enrollment.CommandText = "INSERT INTO CourseEnrollment(StudentId,CourseOfferingId,EnrolledAt) VALUES($student,$offering,$date)";
            enrollment.Parameters.AddWithValue("$student", studentId);
            enrollment.Parameters.AddWithValue("$offering", offeringId);
            enrollment.Parameters.AddWithValue("$date", DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            enrollment.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public IReadOnlyList<LedgerRow> ListEnrollments(string search)
    {
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT CE.Id,S.StudentNumber,S.FirstName || ' ' || S.LastName,P.Name,T.Name,C.Code || ' · ' || C.Name,
                ifnull(F.FirstName || ' ' || F.LastName,'Unassigned'),CE.EnrolledAt
            FROM CourseEnrollment CE JOIN Student S ON S.Id=CE.StudentId
            JOIN CourseOffering O ON O.Id=CE.CourseOfferingId JOIN Course C ON C.Id=O.CourseId
            JOIN Term T ON T.Id=O.TermId LEFT JOIN Faculty F ON F.Id=O.FacultyId
            JOIN ProgramEnrollment PE ON PE.StudentId=CE.StudentId AND PE.TermId=O.TermId
            JOIN Program P ON P.Id=PE.ProgramId
            WHERE $search='' OR S.StudentNumber || ' ' || S.FirstName || ' ' || S.LastName || ' ' ||
                C.Code || ' ' || C.Name || ' ' || T.Name LIKE $pattern COLLATE NOCASE
            ORDER BY CE.Id DESC LIMIT 300
            """;
        command.Parameters.AddWithValue("$search", search.Trim());
        command.Parameters.AddWithValue("$pattern", $"%{search.Trim()}%");
        using var reader = command.ExecuteReader();
        var rows = new List<LedgerRow>();
        while (reader.Read())
            rows.Add(new LedgerRow(reader.GetInt64(0), Enumerable.Range(1, 7).Select(reader.GetString).ToArray(), false, false));
        return rows;
    }

    public void AddTuitionCharge(long studentId, long termId, decimal amount, string dueDate, string description)
    {
        var minor = ToMinorUnits(amount);
        var date = ParseDate("Due date", dueDate);
        if (string.IsNullOrWhiteSpace(description) || description.Trim().Length > 200)
            throw new InvalidOperationException("Enter a description of 1 to 200 characters.");
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO TuitionCharge(StudentId,TermId,AmountMinor,DueDate,Description) VALUES($student,$term,$amount,$date,$description)";
        command.Parameters.AddWithValue("$student", studentId);
        command.Parameters.AddWithValue("$term", termId);
        command.Parameters.AddWithValue("$amount", minor);
        command.Parameters.AddWithValue("$date", date);
        command.Parameters.AddWithValue("$description", description.Trim());
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<LedgerRow> ListTuition(string search)
    {
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT C.Id,S.StudentNumber,S.FirstName || ' ' || S.LastName,T.Name,C.Description,C.DueDate,
                C.AmountMinor-ifnull((SELECT sum(P.AmountMinor) FROM TuitionPayment P WHERE P.TuitionChargeId=C.Id AND P.Status='Paid'),0),
                C.AmountMinor,(SELECT count(*) FROM TuitionPayment P WHERE P.TuitionChargeId=C.Id AND P.Status='Paid')
            FROM TuitionCharge C JOIN Student S ON S.Id=C.StudentId JOIN Term T ON T.Id=C.TermId
            WHERE $search='' OR S.StudentNumber || ' ' || S.FirstName || ' ' || S.LastName || ' ' || T.Name LIKE $pattern COLLATE NOCASE
            ORDER BY C.DueDate DESC,C.Id DESC LIMIT 300
            """;
        command.Parameters.AddWithValue("$search", search.Trim());
        command.Parameters.AddWithValue("$pattern", $"%{search.Trim()}%");
        using var reader = command.ExecuteReader();
        var rows = new List<LedgerRow>();
        while (reader.Read())
        {
            var remaining = Math.Max(0, reader.GetInt64(6));
            rows.Add(new LedgerRow(reader.GetInt64(0), [reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), FormatMinor(reader.GetInt64(7)), FormatMinor(reader.GetInt64(7) - remaining), FormatMinor(remaining)], remaining > 0, reader.GetInt32(8) > 0));
        }
        return rows;
    }

    public IReadOnlyList<LedgerRow> ListTuitionPayments(long chargeId)
    {
        return ListPayments("TuitionPayment", "TuitionChargeId", chargeId);
    }

    private IReadOnlyList<LedgerRow> ListPayments(string table, string fk, long id)
    {
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT Id,PaidAt,AmountMinor,Method,ifnull(Reference,'—'),Status,ifnull(VoidReason,'') FROM {table} WHERE {fk}=$id ORDER BY PaidAt DESC,Id DESC LIMIT 50";
        command.Parameters.AddWithValue("$id", id);
        using var reader = command.ExecuteReader();
        var rows = new List<LedgerRow>();
        while (reader.Read())
            rows.Add(new LedgerRow(reader.GetInt64(0), [reader.GetString(1), FormatMinor(reader.GetInt64(2)), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetString(6)], false, reader.GetString(5) == "Paid"));
        return rows;
    }

    public void PayTuition(long chargeId, decimal amount, string date, string method, string? reference)
    {
        RecordPayment("TuitionCharge", "TuitionPayment", "TuitionChargeId", chargeId, amount, date, method, reference);
    }

    public void VoidTuitionPayment(long paymentId, string reason) => VoidStoredPayment("TuitionPayment", paymentId, reason);

    public void AddSalaryDue(long facultyId, string month, decimal amount)
    {
        var minor = ToMinorUnits(amount);
        if (!DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new InvalidOperationException("Choose a valid salary month.");
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO FacultySalary(FacultyId,Month,AmountMinor) VALUES($faculty,$month,$amount)";
        command.Parameters.AddWithValue("$faculty", facultyId);
        command.Parameters.AddWithValue("$month", month);
        command.Parameters.AddWithValue("$amount", minor);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<LedgerRow> ListSalaries(string search)
    {
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT S.Id,F.FacultyNumber,F.FirstName || ' ' || F.LastName,S.Month,S.AmountMinor,
                S.AmountMinor-ifnull((SELECT sum(P.AmountMinor) FROM SalaryPayment P WHERE P.SalaryId=S.Id AND P.Status='Paid'),0),
                (SELECT count(*) FROM SalaryPayment P WHERE P.SalaryId=S.Id AND P.Status='Paid')
            FROM FacultySalary S JOIN Faculty F ON F.Id=S.FacultyId
            WHERE $search='' OR F.FacultyNumber || ' ' || F.FirstName || ' ' || F.LastName || ' ' || S.Month LIKE $pattern COLLATE NOCASE
            ORDER BY S.Month DESC,F.LastName LIMIT 300
            """;
        command.Parameters.AddWithValue("$search", search.Trim());
        command.Parameters.AddWithValue("$pattern", $"%{search.Trim()}%");
        using var reader = command.ExecuteReader();
        var rows = new List<LedgerRow>();
        while (reader.Read())
        {
            var remaining = Math.Max(0, reader.GetInt64(5));
            rows.Add(new LedgerRow(reader.GetInt64(0), [reader.GetString(1), reader.GetString(2), reader.GetString(3), FormatMinor(reader.GetInt64(4)), FormatMinor(reader.GetInt64(4) - remaining), FormatMinor(remaining)], remaining > 0, reader.GetInt32(6) > 0));
        }
        return rows;
    }

    public IReadOnlyList<LedgerRow> ListSalaryPayments(long salaryId) => ListPayments("SalaryPayment", "SalaryId", salaryId);

    public void PaySalary(long salaryId, decimal amount, string date, string method, string? reference)
    {
        RecordPayment("FacultySalary", "SalaryPayment", "SalaryId", salaryId, amount, date, method, reference);
    }

    public void VoidSalaryPayment(long paymentId, string reason) => VoidStoredPayment("SalaryPayment", paymentId, reason);

    private void RecordPayment(string sourceTable, string paymentTable, string fk, long id, decimal amount, string date, string method, string? reference)
    {
        var minor = ToMinorUnits(amount);
        var parsedDate = ParseDate("Payment date", date);
        if (string.IsNullOrWhiteSpace(method) || method.Trim().Length > 80)
            throw new InvalidOperationException("Enter a payment method of 1 to 80 characters.");
        if (!string.IsNullOrWhiteSpace(reference) && reference.Trim().Length > 100)
            throw new InvalidOperationException("The payment reference must be 100 characters or fewer.");

        using var connection = OpenAdmin();
        using var transaction = connection.BeginTransaction();
        using var check = connection.CreateCommand();
        check.Transaction = transaction;
        check.CommandText = $"SELECT AmountMinor-ifnull((SELECT sum(AmountMinor) FROM {paymentTable} WHERE {fk}=$id AND Status='Paid'),0) FROM {sourceTable} WHERE Id=$id";
        check.Parameters.AddWithValue("$id", id);
        var balance = check.ExecuteScalar();
        if (balance is null or DBNull)
            throw new InvalidOperationException("The balance record could not be found.");
        if (minor > Convert.ToInt64(balance, CultureInfo.InvariantCulture))
            throw new InvalidOperationException("The payment exceeds the outstanding balance.");

        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = $"INSERT INTO {paymentTable}({fk},AmountMinor,PaidAt,Method,Reference) VALUES($id,$amount,$date,$method,$reference)";
        insert.Parameters.AddWithValue("$id", id);
        insert.Parameters.AddWithValue("$amount", minor);
        insert.Parameters.AddWithValue("$date", parsedDate);
        insert.Parameters.AddWithValue("$method", method.Trim());
        insert.Parameters.AddWithValue("$reference", string.IsNullOrWhiteSpace(reference) ? DBNull.Value : reference.Trim());
        insert.ExecuteNonQuery();
        transaction.Commit();
    }

    private void VoidStoredPayment(string paymentTable, long id, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 200)
            throw new InvalidOperationException("Enter a void reason of 1 to 200 characters.");
        using var connection = OpenAdmin();
        using var command = connection.CreateCommand();
        command.CommandText = $"UPDATE {paymentTable} SET Status='Voided',VoidReason=$reason WHERE Id=$id AND Status='Paid'";
        command.Parameters.AddWithValue("$reason", reason.Trim());
        command.Parameters.AddWithValue("$id", id);
        if (command.ExecuteNonQuery() == 0)
            throw new InvalidOperationException("This payment is already voided or no longer exists.");
    }

    public IReadOnlyList<AttendanceEntry> GetAttendance(long offeringId, string date)
    {
        var parsedDate = ParseDate("Attendance date", date);
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        RequireTeachingAccess(connection, transaction, offeringId, TeachingAccess.Read);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT S.Id,S.StudentNumber,S.FirstName || ' ' || S.LastName,ifnull(A.Status,'Unrecorded')
            FROM CourseEnrollment CE JOIN Student S ON S.Id=CE.StudentId
            LEFT JOIN Attendance A ON A.StudentId=CE.StudentId AND A.CourseOfferingId=CE.CourseOfferingId AND A.AttendanceDate=$date
            WHERE CE.CourseOfferingId=$offering ORDER BY S.LastName,S.FirstName
            """;
        command.Parameters.AddWithValue("$date", parsedDate);
        command.Parameters.AddWithValue("$offering", offeringId);
        using var reader = command.ExecuteReader();
        var rows = new List<AttendanceEntry>();
        while (reader.Read())
            rows.Add(new AttendanceEntry(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        return rows;
    }

    public IReadOnlyList<AttendanceSummaryEntry> GetAttendanceSummary(long offeringId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        RequireTeachingAccess(connection, transaction, offeringId, TeachingAccess.Read);
        return ReadAttendanceSummary(connection, transaction, offeringId, studentId: null);
    }

    private static IReadOnlyList<AttendanceSummaryEntry> ReadAttendanceSummary(
        SqliteConnection connection, SqliteTransaction transaction, long offeringId, long? studentId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT S.StudentNumber,S.FirstName || ' ' || S.LastName,
                sum(CASE WHEN A.Status='Present' THEN 1 ELSE 0 END),
                sum(CASE WHEN A.Status='Late' THEN 1 ELSE 0 END),
                sum(CASE WHEN A.Status='Absent' THEN 1 ELSE 0 END),
                sum(CASE WHEN A.Status='Excused' THEN 1 ELSE 0 END),
                sum(CASE WHEN A.Status IN ('Present','Late') THEN 1 ELSE 0 END),
                sum(CASE WHEN A.Status IN ('Present','Late','Absent') THEN 1 ELSE 0 END)
            FROM CourseEnrollment CE JOIN Student S ON S.Id=CE.StudentId
            LEFT JOIN Attendance A ON A.StudentId=CE.StudentId AND A.CourseOfferingId=CE.CourseOfferingId
            WHERE CE.CourseOfferingId=$offering AND ($student IS NULL OR CE.StudentId=$student)
            GROUP BY CE.StudentId ORDER BY S.LastName,S.FirstName
            """;
        command.Parameters.AddWithValue("$offering", offeringId);
        command.Parameters.AddWithValue("$student", (object?)studentId ?? DBNull.Value);
        using var reader = command.ExecuteReader();
        var rows = new List<AttendanceSummaryEntry>();
        while (reader.Read())
        {
            var attended = reader.GetInt32(6);
            var considered = reader.GetInt32(7);
            var percentage = considered == 0 ? "—" : $"{(double)attended / considered * 100:0.0}%";
            rows.Add(new AttendanceSummaryEntry(reader.GetString(0), reader.GetString(1), reader.GetInt32(2),
                reader.GetInt32(3), reader.GetInt32(4), reader.GetInt32(5), percentage));
        }
        return rows;
    }

    public void SaveAttendance(long offeringId, string date, IReadOnlyDictionary<long, string> records)
    {
        var parsedDate = ParseDate("Attendance date", date);
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        RequireTeachingAccess(connection, transaction, offeringId, TeachingAccess.Record);
        using var enrollment = connection.CreateCommand();
        enrollment.Transaction = transaction;
        enrollment.CommandText = "SELECT StudentId FROM CourseEnrollment WHERE CourseOfferingId=$offering";
        enrollment.Parameters.AddWithValue("$offering", offeringId);
        var enrolledIds = new HashSet<long>();
        using (var reader = enrollment.ExecuteReader())
        {
            while (reader.Read())
                enrolledIds.Add(reader.GetInt64(0));
        }
        if (records.Keys.Any(id => !enrolledIds.Contains(id)))
            throw new InvalidOperationException("Attendance can only be saved for students enrolled in this course offering.");

        foreach (var (studentId, status) in records)
        {
            if (status == "Unrecorded")
            {
                using var remove = connection.CreateCommand();
                remove.Transaction = transaction;
                remove.CommandText = "DELETE FROM Attendance WHERE StudentId=$student AND CourseOfferingId=$offering AND AttendanceDate=$date";
                remove.Parameters.AddWithValue("$student", studentId);
                remove.Parameters.AddWithValue("$offering", offeringId);
                remove.Parameters.AddWithValue("$date", parsedDate);
                remove.ExecuteNonQuery();
                continue;
            }

            if (status is not ("Present" or "Late" or "Absent" or "Excused"))
                throw new InvalidOperationException("Choose a valid attendance status.");
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO Attendance(StudentId,CourseOfferingId,AttendanceDate,Status) VALUES($student,$offering,$date,$status)
                ON CONFLICT(StudentId,CourseOfferingId,AttendanceDate) DO UPDATE SET Status=excluded.Status
                """;
            command.Parameters.AddWithValue("$student", studentId);
            command.Parameters.AddWithValue("$offering", offeringId);
            command.Parameters.AddWithValue("$date", parsedDate);
            command.Parameters.AddWithValue("$status", status);
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public IReadOnlyList<ExamEntry> GetExams(long offeringId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        RequireTeachingAccess(connection, transaction, offeringId, TeachingAccess.Read);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT Id,Name,ExamDate,MaximumMark FROM Exam WHERE CourseOfferingId=$offering ORDER BY ExamDate,Name";
        command.Parameters.AddWithValue("$offering", offeringId);
        using var reader = command.ExecuteReader();
        var rows = new List<ExamEntry>();
        while (reader.Read())
            rows.Add(new ExamEntry(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), Convert.ToDecimal(reader.GetDouble(3), CultureInfo.InvariantCulture)));
        return rows;
    }

    public void CreateExam(long offeringId, string name, string date, decimal maximumMark)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
            throw new InvalidOperationException("Enter an exam name of 1 to 100 characters.");
        if (maximumMark <= 0 || maximumMark > 1_000_000)
            throw new InvalidOperationException("The maximum mark must be greater than zero.");
        var parsedDate = ParseDate("Exam date", date);
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        RequireTeachingAccess(connection, transaction, offeringId, TeachingAccess.ManageExams);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO Exam(CourseOfferingId,Name,ExamDate,MaximumMark) VALUES($offering,$name,$date,$maximum)";
        command.Parameters.AddWithValue("$offering", offeringId);
        command.Parameters.AddWithValue("$name", name.Trim());
        command.Parameters.AddWithValue("$date", parsedDate);
        command.Parameters.AddWithValue("$maximum", maximumMark);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public void UpdateExam(long examId, string name, string date, decimal maximumMark)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
            throw new InvalidOperationException("Enter an exam name of 1 to 100 characters.");
        if (maximumMark <= 0 || maximumMark > 1_000_000)
            throw new InvalidOperationException("The maximum mark must be greater than zero.");
        var parsedDate = ParseDate("Exam date", date);
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        RequireTeachingAccess(connection, transaction, examId, TeachingAccess.ManageExams, examId: true);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE Exam SET Name=$name,ExamDate=$date,MaximumMark=$maximum
            WHERE Id=$id AND NOT EXISTS(SELECT 1 FROM Mark WHERE ExamId=$id AND Mark>$maximum)
            """;
        command.Parameters.AddWithValue("$id", examId);
        command.Parameters.AddWithValue("$name", name.Trim());
        command.Parameters.AddWithValue("$date", parsedDate);
        command.Parameters.AddWithValue("$maximum", maximumMark);
        if (command.ExecuteNonQuery() == 0)
            throw new InvalidOperationException("This change is invalid. Check the maximum mark against marks already recorded.");
        transaction.Commit();
    }

    public void DeleteExam(long examId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        RequireTeachingAccess(connection, transaction, examId, TeachingAccess.ManageExams, examId: true);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "DELETE FROM Exam WHERE Id=$id";
        command.Parameters.AddWithValue("$id", examId);
        try
        {
            if (command.ExecuteNonQuery() == 0)
                throw new InvalidOperationException("This exam has already been deleted.");
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode == 19)
        {
            throw new InvalidOperationException("An exam with recorded marks cannot be deleted.");
        }
        transaction.Commit();
    }

    public IReadOnlyList<Choice> GetEnrolledStudents(long offeringId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        RequireTeachingAccess(connection, transaction, offeringId, TeachingAccess.Read);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT S.Id,S.StudentNumber || ' · ' || S.FirstName || ' ' || S.LastName FROM CourseEnrollment CE JOIN Student S ON S.Id=CE.StudentId WHERE CE.CourseOfferingId=$offering ORDER BY S.LastName,S.FirstName";
        command.Parameters.AddWithValue("$offering", offeringId);
        using var reader = command.ExecuteReader();
        var rows = new List<Choice>();
        while (reader.Read())
            rows.Add(new Choice(reader.GetInt64(0).ToString(CultureInfo.InvariantCulture), reader.GetString(1)));
        return rows;
    }

    public void SaveMark(long examId, long studentId, decimal mark)
    {
        if (mark < 0 || mark > 1_000_000)
            throw new InvalidOperationException("Enter a mark between zero and 1,000,000.");
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        RequireTeachingAccess(connection, transaction, examId, TeachingAccess.Record, examId: true);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO Mark(ExamId,StudentId,Mark)
            SELECT E.Id,CE.StudentId,$mark FROM Exam E JOIN CourseEnrollment CE ON CE.CourseOfferingId=E.CourseOfferingId
            WHERE E.Id=$exam AND CE.StudentId=$student AND $mark<=E.MaximumMark
            ON CONFLICT(ExamId,StudentId) DO UPDATE SET Mark=excluded.Mark
            """;
        command.Parameters.AddWithValue("$exam", examId);
        command.Parameters.AddWithValue("$student", studentId);
        command.Parameters.AddWithValue("$mark", mark);
        if (command.ExecuteNonQuery() == 0)
            throw new InvalidOperationException("This student must be enrolled in the exam's course, and the mark must not exceed the exam maximum.");
        transaction.Commit();
    }

    public IReadOnlyList<ResultEntry> GetResults(long offeringId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        RequireTeachingAccess(connection, transaction, offeringId, TeachingAccess.Read);
        return ReadResults(connection, transaction, offeringId, studentId: null);
    }

    private static IReadOnlyList<ResultEntry> ReadResults(
        SqliteConnection connection, SqliteTransaction transaction, long offeringId, long? studentId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT S.StudentNumber,S.FirstName || ' ' || S.LastName,
                ifnull((SELECT group_concat(E.Name || ': ' ||
                        CASE WHEN M.Mark IS NULL THEN 'Pending' ELSE printf('%g',M.Mark) END ||
                        '/' || printf('%g',E.MaximumMark), ' · ')
                    FROM Exam E LEFT JOIN Mark M ON M.ExamId=E.Id AND M.StudentId=S.Id
                    WHERE E.CourseOfferingId=$offering),'—'),
                (SELECT count(*) FROM Exam E WHERE E.CourseOfferingId=$offering),
                (SELECT count(*) FROM Exam E JOIN Mark M ON M.ExamId=E.Id AND M.StudentId=S.Id WHERE E.CourseOfferingId=$offering),
                (SELECT ifnull(sum(M.Mark),0) FROM Exam E JOIN Mark M ON M.ExamId=E.Id AND M.StudentId=S.Id WHERE E.CourseOfferingId=$offering),
                (SELECT ifnull(sum(E.MaximumMark),0) FROM Exam E WHERE E.CourseOfferingId=$offering)
            FROM CourseEnrollment CE JOIN Student S ON S.Id=CE.StudentId WHERE CE.CourseOfferingId=$offering AND ($student IS NULL OR CE.StudentId=$student)
            ORDER BY S.LastName,S.FirstName
            """;
        command.Parameters.AddWithValue("$offering", offeringId);
        command.Parameters.AddWithValue("$student", (object?)studentId ?? DBNull.Value);
        using var reader = command.ExecuteReader();
        var rows = new List<ResultEntry>();
        while (reader.Read())
        {
            var exams = reader.GetInt32(3);
            var completed = reader.GetInt32(4);
            var pending = exams == 0 || exams != completed;
            var percentage = pending ? 0 : Math.Round(reader.GetDouble(5) / reader.GetDouble(6) * 100, 2, MidpointRounding.AwayFromZero);
            rows.Add(new ResultEntry(reader.GetString(0), reader.GetString(1), reader.GetString(2), pending ? "Pending" : $"{percentage:0.00}%", pending ? "—" : GradeAt(percentage), pending));
        }
        return rows;
    }

    public IReadOnlyList<LedgerRow> GetPaymentHistory(string source, long id) => source switch
    {
        "tuition" => ListTuitionPayments(id),
        "salary" => ListSalaryPayments(id),
        _ => []
    };

    public void VoidPayment(string source, long paymentId, string reason)
    {
        if (source == "tuition") VoidTuitionPayment(paymentId, reason);
        else if (source == "salary") VoidSalaryPayment(paymentId, reason);
        else throw new InvalidOperationException("Unknown payment ledger.");
    }

    public static string GradeAt(double percentage) => percentage switch
    {
        >= 90 => "A",
        >= 80 => "B",
        >= 70 => "C",
        >= 60 => "D",
        _ => "F"
    };

    public static string FormatMinor(long amount) => $"{MinorToMajor(amount):N2}";
    public static decimal MinorToMajor(long amount) => amount / 100m;

    private static long ToMinorUnits(decimal amount)
    {
        if (amount <= 0 || amount > 9_000_000_000_000m)
            throw new InvalidOperationException("Enter an amount greater than zero.");
        if (decimal.Round(amount, 2, MidpointRounding.AwayFromZero) != amount)
            throw new InvalidOperationException("Amounts can have no more than two decimal places.");
        return checked((long)(amount * 100m));
    }

    private static string ParseDate(string label, string value)
    {
        if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
            !DateOnly.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out date))
            throw new InvalidOperationException($"Enter a valid {label.ToLowerInvariant()}.");
        return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static object ParseEmail(string label, string value)
    {
        try
        {
            var email = new MailAddress(value);
            if (email.Address != value || value.Length > 254)
                throw new FormatException();
            return value;
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"Enter a valid email address for {label.ToLowerInvariant()}.");
        }
    }

    private static void ValidateCurrency(string currency)
    {
        if (currency.Trim().Length != 3 || currency.Trim().Any(x => !char.IsAsciiLetter(x)))
            throw new InvalidOperationException("Enter a three-letter currency code such as PKR, USD, or GBP.");
    }

    private static void ValidatePassword(string password)
    {
        if (password.Length < 10 || password.Length > 256)
            throw new InvalidOperationException("Use a password between 10 and 256 characters.");
    }

    private static byte[] HashPassword(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, PasswordIterations, HashAlgorithmName.SHA256, 32);

    public void Dispose() { }
}
