using Microsoft.Data.Sqlite;

namespace UniversityManagementSystem;

internal sealed record ClassOffering(long Id, string Course, string Term, string Status, bool Archived, int EnrollmentCount)
{
    public bool CanManageExams => !Archived && Status is "Active" or "Upcoming";
    public bool CanRecord => !Archived && Status == "Active";
    public string Label => $"{Course} / {Term}";
}

internal sealed record StudentCourse(long Id, string Course, string Term, string Instructor, string Status)
{
    public string Label => $"{Course} / {Term}";
}

internal sealed record StudentAttendance(AttendanceSummaryEntry Summary, IReadOnlyList<string[]> Dates);
internal sealed record StudentTuition(long Id, string Term, string Description, string DueDate, long Charged, long Paid);

internal sealed partial class UniversityDatabase
{
    private enum TeachingAccess { Read, ManageExams, Record }

    public IReadOnlyList<ClassOffering> GetClassOfferings()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var session = RequireSession(connection, transaction);
        if (session.User.Role == UserRole.Student)
            throw new UnauthorizedAccessException("Your account does not have access to class rosters.");

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT O.Id,C.Code || ' · ' || C.Name,T.Name,T.Status,(O.IsArchived=1 OR T.IsArchived=1),
                   (SELECT count(*) FROM CourseEnrollment CE WHERE CE.CourseOfferingId=O.Id)
            FROM CourseOffering O JOIN Course C ON C.Id=O.CourseId JOIN Term T ON T.Id=O.TermId
            WHERE ($faculty IS NULL AND O.IsArchived=0) OR O.FacultyId=$faculty
            ORDER BY T.StartDate DESC,C.Code
            """;
        command.Parameters.AddWithValue("$faculty", (object?)session.ProfileId ?? DBNull.Value);
        using var reader = command.ExecuteReader();
        var rows = new List<ClassOffering>();
        while (reader.Read())
        {
            rows.Add(new ClassOffering(reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetBoolean(4), reader.GetInt32(5)));
        }
        return rows;
    }

    private void RequireTeachingAccess(
        SqliteConnection connection, SqliteTransaction transaction, long id, TeachingAccess access, bool examId = false)
    {
        var session = RequireSession(connection, transaction);
        if (session.User.Role == UserRole.Admin)
            return;
        if (session.User.Role != UserRole.Teacher)
            throw new UnauthorizedAccessException("Your account does not have access to class rosters.");

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        var offering = examId ? "(SELECT CourseOfferingId FROM Exam WHERE Id=$id)" : "$id";
        command.CommandText = $"""
            SELECT T.Status,(O.IsArchived=1 OR T.IsArchived=1)
            FROM CourseOffering O JOIN Term T ON T.Id=O.TermId
            WHERE O.Id={offering} AND O.FacultyId=$faculty
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$faculty", session.ProfileId!.Value);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
            throw new UnauthorizedAccessException("This course offering is no longer assigned to you.");
        if (access == TeachingAccess.Read)
            return;

        var status = reader.GetString(0);
        var archived = reader.GetBoolean(1);
        if (archived || status == "Completed")
            throw new UnauthorizedAccessException("This course offering is read-only.");
        if (access == TeachingAccess.Record && status != "Active")
            throw new UnauthorizedAccessException("Attendance and marks can be recorded during active terms.");
    }

    public IReadOnlyList<string[]> GetMyPrograms()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var studentId = RequireSession(connection, transaction, UserRole.Student).ProfileId!.Value;
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT T.Name,P.Code || ' · ' || P.Name,T.Status
            FROM ProgramEnrollment PE JOIN Program P ON P.Id=PE.ProgramId JOIN Term T ON T.Id=PE.TermId
            WHERE PE.StudentId=$student ORDER BY T.StartDate DESC,P.Code
            """;
        command.Parameters.AddWithValue("$student", studentId);
        return ReadTextRows(command);
    }

    public IReadOnlyList<StudentCourse> GetMyCourses()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var studentId = RequireSession(connection, transaction, UserRole.Student).ProfileId!.Value;
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT O.Id,C.Code || ' · ' || C.Name,T.Name,coalesce(F.FirstName || ' ' || F.LastName,'Unassigned'),T.Status
            FROM CourseEnrollment CE JOIN CourseOffering O ON O.Id=CE.CourseOfferingId
            JOIN Course C ON C.Id=O.CourseId JOIN Term T ON T.Id=O.TermId LEFT JOIN Faculty F ON F.Id=O.FacultyId
            WHERE CE.StudentId=$student ORDER BY T.StartDate DESC,C.Code
            """;
        command.Parameters.AddWithValue("$student", studentId);
        using var reader = command.ExecuteReader();
        var rows = new List<StudentCourse>();
        while (reader.Read())
            rows.Add(new StudentCourse(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
        return rows;
    }

    public StudentAttendance GetMyAttendance(long offeringId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var studentId = RequireSession(connection, transaction, UserRole.Student).ProfileId!.Value;
        RequireEnrollment(connection, transaction, studentId, offeringId);
        var summary = ReadAttendanceSummary(connection, transaction, offeringId, studentId).Single();

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT AttendanceDate,Status FROM Attendance
            WHERE StudentId=$student AND CourseOfferingId=$offering ORDER BY AttendanceDate DESC
            """;
        command.Parameters.AddWithValue("$student", studentId);
        command.Parameters.AddWithValue("$offering", offeringId);
        return new StudentAttendance(summary, ReadTextRows(command));
    }

    public ResultEntry? GetMyResults(long offeringId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var studentId = RequireSession(connection, transaction, UserRole.Student).ProfileId!.Value;
        var status = RequireEnrollment(connection, transaction, studentId, offeringId);
        return status == "Completed" ? ReadResults(connection, transaction, offeringId, studentId).Single() : null;
    }

    private static string RequireEnrollment(SqliteConnection connection, SqliteTransaction transaction, long studentId, long offeringId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT T.Status
            FROM CourseEnrollment CE JOIN CourseOffering O ON O.Id=CE.CourseOfferingId JOIN Term T ON T.Id=O.TermId
            WHERE CE.StudentId=$student AND CE.CourseOfferingId=$offering
            """;
        command.Parameters.AddWithValue("$student", studentId);
        command.Parameters.AddWithValue("$offering", offeringId);
        return command.ExecuteScalar() as string
            ?? throw new UnauthorizedAccessException("You are not enrolled in this course offering.");
    }

    public IReadOnlyList<StudentTuition> GetMyTuition()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var studentId = RequireSession(connection, transaction, UserRole.Student).ProfileId!.Value;
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT C.Id,T.Name,C.Description,C.DueDate,C.AmountMinor,
                   coalesce((SELECT sum(P.AmountMinor) FROM TuitionPayment P WHERE P.TuitionChargeId=C.Id AND P.Status='Paid'),0)
            FROM TuitionCharge C JOIN Term T ON T.Id=C.TermId WHERE C.StudentId=$student
            ORDER BY C.DueDate DESC,C.Id DESC
            """;
        command.Parameters.AddWithValue("$student", studentId);
        using var reader = command.ExecuteReader();
        var rows = new List<StudentTuition>();
        while (reader.Read())
            rows.Add(new StudentTuition(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetInt64(4), reader.GetInt64(5)));
        return rows;
    }

    public IReadOnlyList<string[]> GetMyTuitionPayments(long chargeId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(deferred: true);
        var studentId = RequireSession(connection, transaction, UserRole.Student).ProfileId!.Value;
        using var check = connection.CreateCommand();
        check.Transaction = transaction;
        check.CommandText = "SELECT 1 FROM TuitionCharge WHERE Id=$charge AND StudentId=$student";
        check.Parameters.AddWithValue("$charge", chargeId);
        check.Parameters.AddWithValue("$student", studentId);
        if (check.ExecuteScalar() is null)
            throw new UnauthorizedAccessException("This tuition charge is not available to your account.");

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT PaidAt,AmountMinor,Method,coalesce(Reference,'—'),Status
            FROM TuitionPayment WHERE TuitionChargeId=$charge ORDER BY PaidAt DESC,Id DESC
            """;
        command.Parameters.AddWithValue("$charge", chargeId);
        using var reader = command.ExecuteReader();
        var rows = new List<string[]>();
        while (reader.Read())
            rows.Add([reader.GetString(0), FormatMinor(reader.GetInt64(1)), reader.GetString(2), reader.GetString(3), reader.GetString(4)]);
        return rows;
    }

    private static List<string[]> ReadTextRows(SqliteCommand command)
    {
        using var reader = command.ExecuteReader();
        var rows = new List<string[]>();
        while (reader.Read())
            rows.Add(Enumerable.Range(0, reader.FieldCount).Select(reader.GetString).ToArray());
        return rows;
    }
}
