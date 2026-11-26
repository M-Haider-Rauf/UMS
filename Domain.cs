namespace UniversityManagementSystem;

internal enum FieldKind
{
    Text,
    Email,
    Integer,
    Date,
    Select,
    TextSelect
}

internal sealed record Choice(string Id, string Label);

internal sealed record FieldDefinition(
    string Name,
    string Label,
    FieldKind Kind = FieldKind.Text,
    bool Required = true,
    string? OptionsSql = null,
    string? Hint = null);

internal sealed record RecordColumn(string Name, string Label, bool Numeric = false);

internal sealed record EntityDefinition(
    string Id,
    string Label,
    string Table,
    string FromSql,
    string ProjectionSql,
    string SearchSql,
    string SortSql,
    IReadOnlyList<FieldDefinition> Fields,
    IReadOnlyList<RecordColumn> Columns);

internal sealed record EntityRecord(
    long Id,
    IReadOnlyDictionary<string, string> Values,
    bool IsArchived);

internal sealed record DashboardData(
    int Students,
    int Faculty,
    int Courses,
    int Departments,
    decimal TuitionOutstanding,
    decimal SalariesOutstanding,
    IReadOnlyList<DashboardOffering> Offerings);

internal sealed record DashboardOffering(
    long Id,
    string CourseCode,
    string CourseName,
    string FacultyName,
    int EnrollmentCount,
    int AttendanceDays,
    int MarksEntered,
    int MarksExpected);

internal static class Catalogue
{
    private const string DepartmentOptions =
        "SELECT Id, Code || ' · ' || Name FROM Department WHERE IsArchived = 0 ORDER BY Code";

    private const string CourseOptions =
        "SELECT Id, Code || ' · ' || Name FROM Course WHERE IsArchived = 0 ORDER BY Code";

    private const string FacultyOptions =
        "SELECT Id, FacultyNumber || ' · ' || FirstName || ' ' || LastName " +
        "FROM Faculty WHERE IsArchived = 0 ORDER BY LastName, FirstName";

    private const string TermOptions =
        "SELECT Id, Name FROM Term WHERE IsArchived = 0 ORDER BY StartDate DESC";

    public static readonly IReadOnlyDictionary<string, EntityDefinition> Entities =
        new Dictionary<string, EntityDefinition>(StringComparer.Ordinal)
        {
            ["students"] = new(
                "students", "Students", "Student", "Student T",
                "T.StudentNumber, T.FirstName || ' ' || T.LastName AS FullName, T.Email, ifnull(T.Phone,'—') AS Phone",
                "T.StudentNumber || ' ' || T.FirstName || ' ' || T.LastName || ' ' || T.Email || ' ' || ifnull(T.Phone,'')",
                "T.LastName, T.FirstName",
                [new("StudentNumber", "Student ID"), new("FirstName", "First name"), new("LastName", "Last name"), new("Email", "Email", FieldKind.Email), new("Phone", "Phone", Required: false)],
                [new("StudentNumber", "Student ID"), new("FullName", "Student"), new("Email", "Email"), new("Phone", "Phone"), new("State", "Record")]),
            ["faculty"] = new(
                "faculty", "Faculty", "Faculty", "Faculty T JOIN Department D ON D.Id=T.DepartmentId",
                "T.FacultyNumber, T.FirstName || ' ' || T.LastName AS FullName, T.JobTitle, D.Name AS Department, T.Email",
                "T.FacultyNumber || ' ' || T.FirstName || ' ' || T.LastName || ' ' || T.Email || ' ' || D.Name",
                "T.LastName, T.FirstName",
                [new("FacultyNumber", "Faculty ID"), new("FirstName", "First name"), new("LastName", "Last name"), new("Email", "Email", FieldKind.Email), new("Phone", "Phone", Required: false), new("DepartmentId", "Department", FieldKind.Select, OptionsSql: DepartmentOptions), new("JobTitle", "Job title")],
                [new("FacultyNumber", "Faculty ID"), new("FullName", "Faculty member"), new("JobTitle", "Job title"), new("Department", "Department"), new("Email", "Email"), new("State", "Record")]),
            ["departments"] = new(
                "departments", "Departments", "Department", "Department T",
                "T.Code, T.Name, ifnull(T.Description,'—') AS Description",
                "T.Code || ' ' || T.Name || ' ' || ifnull(T.Description,'')", "T.Code",
                [new("Code", "Department code"), new("Name", "Department name"), new("Description", "Description", Required: false)],
                [new("Code", "Code"), new("Name", "Department"), new("Description", "Description"), new("State", "Record")]),
            ["programs"] = new(
                "programs", "Programs", "Program", "Program T JOIN Department D ON D.Id=T.DepartmentId",
                "T.Code, T.Name, T.DegreeLevel, T.DurationYears, D.Name AS Department",
                "T.Code || ' ' || T.Name || ' ' || D.Name || ' ' || T.DegreeLevel", "D.Code, T.Code",
                [new("DepartmentId", "Department", FieldKind.Select, OptionsSql: DepartmentOptions), new("Code", "Program code"), new("Name", "Program name"), new("DegreeLevel", "Degree level", Hint: "For example, Bachelor of Science"), new("DurationYears", "Duration in years", FieldKind.Integer)],
                [new("Code", "Code"), new("Name", "Program"), new("DegreeLevel", "Degree"), new("DurationYears", "Years", Numeric: true), new("Department", "Department"), new("State", "Record")]),
            ["courses"] = new(
                "courses", "Courses", "Course", "Course T JOIN Department D ON D.Id=T.DepartmentId",
                "T.Code, T.Name, T.CreditHours, D.Name AS Department",
                "T.Code || ' ' || T.Name || ' ' || D.Name", "D.Code, T.Code",
                [new("DepartmentId", "Department", FieldKind.Select, OptionsSql: DepartmentOptions), new("Code", "Course code"), new("Name", "Course name"), new("CreditHours", "Credit hours", FieldKind.Integer)],
                [new("Code", "Course code"), new("Name", "Course"), new("CreditHours", "Credits", Numeric: true), new("Department", "Department"), new("State", "Record")]),
            ["terms"] = new(
                "terms", "Academic terms", "Term", "Term T",
                "T.Name, T.StartDate, T.EndDate, T.Status",
                "T.Name || ' ' || T.StartDate || ' ' || T.EndDate || ' ' || T.Status", "T.StartDate DESC",
                [new("Name", "Term name"), new("StartDate", "Start date", FieldKind.Date), new("EndDate", "End date", FieldKind.Date), new("Status", "Status", FieldKind.TextSelect, OptionsSql: "SELECT 'Active', 'Active' UNION ALL SELECT 'Upcoming', 'Upcoming' UNION ALL SELECT 'Completed', 'Completed'")],
                [new("Name", "Term"), new("StartDate", "Starts"), new("EndDate", "Ends"), new("Status", "Status"), new("State", "Record")]),
            ["offerings"] = new(
                "offerings", "Course offerings", "CourseOffering", "CourseOffering T JOIN Course C ON C.Id=T.CourseId JOIN Term A ON A.Id=T.TermId LEFT JOIN Faculty F ON F.Id=T.FacultyId",
                "C.Code AS CourseCode, C.Name AS CourseName, A.Name AS Term, ifnull(F.FirstName || ' ' || F.LastName,'Unassigned') AS Faculty",
                "C.Code || ' ' || C.Name || ' ' || A.Name || ' ' || ifnull(F.FirstName,'') || ' ' || ifnull(F.LastName,'')",
                "A.StartDate DESC, C.Code",
                [new("CourseId", "Course", FieldKind.Select, OptionsSql: CourseOptions), new("TermId", "Academic term", FieldKind.Select, OptionsSql: TermOptions), new("FacultyId", "Instructor", FieldKind.Select, Required: false, OptionsSql: FacultyOptions)],
                [new("CourseCode", "Course"), new("CourseName", "Title"), new("Term", "Academic term"), new("Faculty", "Instructor"), new("State", "Record")]),
        };
}
