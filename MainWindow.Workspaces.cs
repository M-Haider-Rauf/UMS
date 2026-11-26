using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace UniversityManagementSystem;

internal sealed partial class MainWindow
{
    private static string ChoiceId(long id) => id.ToString(CultureInfo.InvariantCulture);

    private static long SelectedIdOrZero(ComboBox combo) => ParseOptionalId(combo) ?? 0;

    private static ComboBox ClassSelector(IEnumerable<ClassOffering> classes, long selected)
        => Ui.Select(classes.Select(course => new Choice(ChoiceId(course.Id), course.Label)), ChoiceId(selected));

    private Control BuildAccountsPage()
    {
        var body = Ui.Vertical(16);
        var search = Ui.SearchInput("Search name, ID, role, or username");
        var searchButton = Ui.Button("Search");
        var results = Ui.Vertical(0);
        var feedback = Ui.Feedback(Ui.Danger);

        void LoadAccounts()
        {
            results.Children.Clear();
            feedback.Text = string.Empty;
            try
            {
                var profiles = _database.ListAccountProfiles(search.Text ?? string.Empty);
                if (profiles.Count == 0)
                {
                    results.Children.Add(Ui.Banner("No matching teacher or student records."));
                    return;
                }

                RecordColumn[] columns = [new("Person", "Person"), new("Login", "Account"), new("Code", "Code")];
                const double actionsWidth = 310;
                results.Children.Add(BuildRecordHeader(columns, actionsWidth));
                results.Children.Add(Ui.Hairline());
                foreach (var profile in profiles)
                {
                    var accountStatus = profile.Username is null
                        ? "Unclaimed"
                        : $"{profile.Username} · {(profile.Enabled ? "Enabled" : "Disabled")}";
                    if (profile.Archived)
                        accountStatus += " · Archived";
                    var codeStatus = profile.CodeExpiresAt is not { } expiry
                        ? "—"
                        : expiry <= DateTimeOffset.UtcNow
                            ? "Expired"
                            : $"{(profile.IsResetCode ? "Reset" : "Claim")} · {expiry.ToLocalTime():g}";
                    var row = BuildLedgerRow([$"{profile.Name} · {profile.Role} · {profile.Number}", accountStatus, codeStatus], columns.Length, actionsWidth);
                    var actions = new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 6,
                        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
                    };

                    if (!profile.Archived && (profile.Username is null || profile.Enabled))
                    {
                        var label = profile.Username is null ? "Issue claim code" : "Issue reset code";
                        var issue = Ui.Button(label);
                        issue.Click += async (_, _) =>
                        {
                            try
                            {
                                var issued = _database.IssueAccountCode(profile.Role, profile.Id);
                                LoadAccounts();
                                await new AccountCodeWindow(profile.Name, issued.IsReset, issued).ShowDialog(this);
                            }
                            catch (Exception exception)
                            {
                                feedback.Text = EntityEditorWindow.FriendlyError(exception);
                            }
                        };
                        actions.Children.Add(issue);
                    }

                    if (profile.CodeExpiresAt is not null)
                    {
                        var revoke = Ui.Button("Revoke");
                        revoke.Click += (_, _) => Apply(() => _database.RevokeAccountCode(profile.Role, profile.Id));
                        actions.Children.Add(revoke);
                    }

                    if (!profile.Archived && profile.Username is not null)
                    {
                        var toggle = Ui.Button(profile.Enabled ? "Disable" : "Enable");
                        toggle.Click += (_, _) => Apply(() => _database.SetAccountEnabled(profile.Role, profile.Id, !profile.Enabled));
                        actions.Children.Add(toggle);
                    }

                    Grid.SetColumn(actions, columns.Length);
                    row.Children.Add(actions);
                    results.Children.Add(row);
                    results.Children.Add(Ui.Hairline());
                }
            }
            catch (Exception exception)
            {
                feedback.Text = EntityEditorWindow.FriendlyError(exception);
            }
        }

        void Apply(Action action)
        {
            try
            {
                action();
                LoadAccounts();
            }
            catch (Exception exception)
            {
                feedback.Text = EntityEditorWindow.FriendlyError(exception);
            }
        }

        searchButton.Click += (_, _) => LoadAccounts();
        search.KeyDown += (_, args) => { if (args.Key == Key.Enter) LoadAccounts(); };
        body.Children.Add(Ui.FilterBar(search, searchButton));
        body.Children.Add(feedback);
        body.Children.Add(Ui.Card(Ui.Table(results, 750)));
        LoadAccounts();
        return PageFrame("Accounts", "Issue sign-in and password reset codes for existing faculty and student records.", null, body);
    }

    private Control BuildMyClassesPage()
    {
        var list = Ui.Vertical(12);
        var classes = _database.GetClassOfferings();
        if (classes.Count == 0)
            list.Children.Add(Ui.Banner("Your course offerings will appear here when the administrator assigns them."));

        foreach (var course in classes)
        {
            var roster = Ui.Button("Attendance");
            roster.Click += (_, _) =>
            {
                _attendanceOfferingId = course.Id;
                Navigate("attendance");
            };
            var exams = Ui.Button("Exams & results");
            exams.Click += (_, _) =>
            {
                _examOfferingId = course.Id;
                Navigate("exams");
            };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { roster, exams } };
            var card = Ui.Vertical(8);
            card.Children.Add(Ui.SectionTitle(course.Course));
            var state = course.Archived ? "Archived" : course.Status;
            card.Children.Add(Ui.MutedText($"{course.Term} · {state} · {course.EnrollmentCount} enrolled", 12));
            card.Children.Add(actions);
            list.Children.Add(Ui.Card(card, new Thickness(16)));
        }
        return PageFrame("My classes", "View the course offerings assigned to you.", null, list);
    }

    private Control BuildMyCoursesPage()
    {
        var body = Ui.Vertical(16);
        var programs = Ui.Vertical(8);
        programs.Children.Add(Ui.SectionTitle("Program enrollments"));
        programs.Children.Add(ReadOnlyTable(["Term", "Program", "Term status"], _database.GetMyPrograms(),
            "You have no program enrollments."));

        var courses = Ui.Vertical(8);
        courses.Children.Add(Ui.SectionTitle("Course offerings"));
        var rows = _database.GetMyCourses().Select(course => new[] { course.Course, course.Term, course.Instructor, course.Status });
        courses.Children.Add(ReadOnlyTable(["Course", "Term", "Teacher", "Term status"], rows, "You have no course enrollments."));
        body.Children.Add(Ui.Card(programs));
        body.Children.Add(Ui.Card(courses));
        return PageFrame("My courses", "View your program and course enrollments by academic term.", null, body);
    }

    private Control BuildMyCourseDetail(bool showResults)
    {
        var body = Ui.Vertical(16);
        var detail = Ui.Vertical(12);
        var courses = _database.GetMyCourses();
        var selector = Ui.Select(courses.Select(course => new Choice(ChoiceId(course.Id), course.Label)));
        if (courses.Count == 0)
        {
            body.Children.Add(Ui.Banner("You have no course enrollments."));
        }
        else
        {
            body.Children.Add(Ui.Card(Ui.Field("Course offering", selector), new Thickness(16)));
            body.Children.Add(Ui.Card(detail));
            selector.SelectionChanged += (_, _) => LoadDetail();
            LoadDetail();
        }

        void LoadDetail()
        {
            detail.Children.Clear();
            if (ParseOptionalId(selector) is not { } offeringId)
                return;
            try
            {
                if (showResults)
                {
                    detail.Children.Add(Ui.SectionTitle("Exam marks and grade"));
                    var result = _database.GetMyResults(offeringId);
                    if (result is null)
                        detail.Children.Add(Ui.Banner("Results will be available when this term is completed."));
                    else
                        detail.Children.Add(ReadOnlyTable(["Exam marks", "Result", "Grade"],
                            [[result.MarkSummary, result.Percentage, result.Grade]], "No results are available."));
                }
                else
                {
                    var attendance = _database.GetMyAttendance(offeringId);
                    var summary = attendance.Summary;
                    detail.Children.Add(Ui.SectionTitle("Attendance totals"));
                    detail.Children.Add(ReadOnlyTable(["Present", "Late", "Absent", "Excused", "Rate"],
                        [[ChoiceId(summary.Present), ChoiceId(summary.Late), ChoiceId(summary.Absent), ChoiceId(summary.Excused), summary.Rate]],
                        "No attendance totals are available."));
                    detail.Children.Add(Ui.SectionTitle("Recorded dates"));
                    detail.Children.Add(ReadOnlyTable(["Date", "Status"], attendance.Dates, "No attendance has been recorded for this course."));
                }
            }
            catch (Exception exception)
            {
                detail.Children.Add(Ui.Banner(EntityEditorWindow.FriendlyError(exception), true));
            }
        }

        return showResults
            ? PageFrame("Results", "View your exam marks and calculated grades for completed terms.", null, body)
            : PageFrame("Attendance", "View your recorded attendance and rate by course offering.", null, body);
    }

    private Control BuildMyFeesPage()
    {
        var body = Ui.Vertical(16);
        var currency = _database.Currency;
        string FormatAmount(long minor) => $"{currency} {UniversityDatabase.FormatMinor(minor)}";
        var charges = _database.GetMyTuition();
        if (charges.Count == 0)
            body.Children.Add(Ui.Banner("No tuition charges are recorded for your account."));

        foreach (var charge in charges)
        {
            var card = Ui.Vertical(8);
            card.Children.Add(Ui.SectionTitle(charge.Description));
            card.Children.Add(Ui.MutedText($"{charge.Term} · Due {charge.DueDate}", 12));
            card.Children.Add(ReadOnlyTable(["Charged", "Paid", "Balance"], [[FormatAmount(charge.Charged),
                FormatAmount(charge.Paid), FormatAmount(Math.Max(0L, charge.Charged - charge.Paid))]], ""));
            var history = Ui.Button("Payment history");
            history.HorizontalAlignment = HorizontalAlignment.Left;
            var paymentRows = Ui.Vertical(8);
            history.Click += (_, _) =>
            {
                paymentRows.Children.Clear();
                try
                {
                    var rows = _database.GetMyTuitionPayments(charge.Id)
                        .Select(row => new[] { row[0], $"{currency} {row[1]}", row[2], row[3], row[4] });
                    paymentRows.Children.Add(ReadOnlyTable(["Date", "Amount", "Method", "Reference", "Status"], rows,
                        "No payments have been recorded for this charge."));
                }
                catch (Exception exception)
                {
                    paymentRows.Children.Add(Ui.Banner(EntityEditorWindow.FriendlyError(exception), true));
                }
            };
            card.Children.Add(history);
            card.Children.Add(paymentRows);
            body.Children.Add(Ui.Card(card));
        }
        return PageFrame("Fees", "View your tuition charges, balances, and recorded payments.", null, body);
    }

    private Control ReadOnlyTable(string[] labels, IEnumerable<string[]> rows, string empty)
    {
        var table = Ui.Vertical(0);
        foreach (var row in rows)
        {
            if (table.Children.Count == 0)
            {
                table.Children.Add(BuildRecordHeader(labels.Select(label => new RecordColumn(label, label)).ToArray(), actionsWidth: null));
                table.Children.Add(Ui.Hairline());
            }
            table.Children.Add(BuildLedgerRow(row, labels.Length));
            table.Children.Add(Ui.Hairline());
        }
        return table.Children.Count == 0 ? Ui.Banner(empty) : Ui.Table(table, 140 * labels.Length);
    }
}
