using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace UniversityManagementSystem;

internal sealed partial class MainWindow : Window
{
    private readonly UniversityDatabase _database;
    private Grid _application = null!;
    private Border _sidebar = null!;
    private ContentControl _pageHost = null!;
    private TextBlock _status = null!;
    private ComboBox _termSelector = null!;
    private readonly List<(Button Button, TextBlock Label, Ellipse Node)> _navigationItems = [];
    private Button? _menuButton;
    private TextBlock? _toolbarUsername;
    private SignedInUser? _user;
    private bool IsAdmin => _user?.Role == UserRole.Admin;
    private string _route = "overview";
    private string _archiveMode = "Active records";
    private long _termId;
    private long _attendanceOfferingId;
    private long _examOfferingId;
    private bool _sidebarOpen;
    private bool _refreshingTermSelector;

    private static readonly (string Id, string Label, string Group)[] AdminNavigation =
    [
        ("overview", "Overview", "Workspace"),
        ("students", "Students", "People"),
        ("faculty", "Faculty", "People"),
        ("departments", "Departments", "Academic structure"),
        ("programs", "Programs", "Academic structure"),
        ("courses", "Courses", "Academic structure"),
        ("terms", "Academic terms", "Academic structure"),
        ("offerings", "Course offerings", "Academic operations"),
        ("enrollment", "Enrollment", "Academic operations"),
        ("attendance", "Attendance", "Academic operations"),
        ("exams", "Exams & results", "Academic operations"),
        ("tuition", "Student fees", "Finance"),
        ("salaries", "Faculty salaries", "Finance"),
        ("accounts", "Accounts", "Workspace"),
        ("settings", "Settings", "Workspace")
    ];

    private static readonly (string Id, string Label, string Group)[] TeacherNavigation =
    [
        ("my-classes", "My classes", "Teaching"),
        ("attendance", "Attendance", "Teaching"),
        ("exams", "Exams & results", "Teaching"),
        ("settings", "Settings", "Workspace")
    ];

    private static readonly (string Id, string Label, string Group)[] StudentNavigation =
    [
        ("my-courses", "My courses", "Academics"),
        ("my-attendance", "Attendance", "Academics"),
        ("my-results", "Results", "Academics"),
        ("my-fees", "Fees", "Finance"),
        ("settings", "Settings", "Workspace")
    ];

    private (string Id, string Label, string Group)[] Navigation => _user?.Role switch
    {
        UserRole.Admin => AdminNavigation,
        UserRole.Teacher => TeacherNavigation,
        UserRole.Student => StudentNavigation,
        _ => []
    };

    public MainWindow(UniversityDatabase database)
    {
        _database = database;
        Title = $"{Ui.UniversityName} · Registrar";
        Width = 1440;
        Height = 900;
        MinWidth = 960;
        MinHeight = 640;
        Background = Ui.Ground;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        KeyDown += OnKeyDown;
        PropertyChanged += (_, args) =>
        {
            if (args.Property == ClientSizeProperty)
                UpdateShellLayout();
        };

        ShowAuthentication(database.NeedsSetup);
    }

    private void OnKeyDown(object? sender, KeyEventArgs args)
    {
        if (args.Key == Key.Escape && _sidebarOpen)
        {
            _sidebarOpen = false;
            UpdateShellLayout();
        }
    }

    private void ShowAuthentication(bool firstRun, string? message = null)
    {
        _database.SignOut();
        _user = null;
        _sidebarOpen = false;
        _navigationItems.Clear();
        _menuButton = null;
        _toolbarUsername = null;
        _route = string.Empty;
        _archiveMode = "Active records";
        _termId = 0;
        _attendanceOfferingId = 0;
        _examOfferingId = 0;
        _refreshingTermSelector = false;

        var panel = new LoginPanel(_database, firstRun, user =>
        {
            _user = user;
            BuildApplicationShell();
        }, OpenAccountClaim, message);
        var scroll = Ui.Scroll(panel);
        scroll.VerticalContentAlignment = VerticalAlignment.Center;
        Content = scroll;

        _application = new Grid();
        _sidebar = Ui.Card(padding: new Thickness(12));
        _pageHost = new ContentControl();
        _status = Ui.MutedText("Ready", 12);
        _termSelector = Ui.Select([]);
    }

    private async Task<string?> OpenAccountClaim()
    {
        var dialog = new AccountClaimWindow(_database);
        return await dialog.ShowDialog<string?>(this);
    }

    private void BuildApplicationShell()
    {
        _route = Navigation[0].Id;
        _termSelector.SelectionChanged += (_, _) =>
        {
            if (_refreshingTermSelector || !IsAdmin)
                return;
            _termId = long.TryParse(Ui.SelectedId(_termSelector), CultureInfo.InvariantCulture, out var selected)
                ? selected
                : 0;
            if (_route == "overview")
                RenderCurrentPage(refreshTermSelector: false);
        };

        _application.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(228)));
        _application.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        _application.Background = Ui.Ground;
        _application.Margin = new Thickness(16);

        BuildSidebar();
        Grid.SetColumn(_sidebar, 0);
        _application.Children.Add(_sidebar);

        var main = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 12 };
        Grid.SetColumn(main, 1);
        _application.Children.Add(main);

        var toolbar = BuildToolbar();
        Grid.SetRow(toolbar, 0);
        main.Children.Add(toolbar);

        Grid.SetRow(_pageHost, 1);
        main.Children.Add(_pageHost);
        var footer = Ui.Card(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { Ui.MutedText(Ui.UniversityName, 11), Ui.MutedText("/", 11), _status }
        }, new Thickness(16, 6));
        Grid.SetRow(footer, 2);
        main.Children.Add(footer);

        Content = _application;
        UpdateShellLayout();
        RenderCurrentPage();
    }

    private void BuildSidebar()
    {
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 4 };
        var identity = Ui.Identity(80);
        identity.Margin = new Thickness(0, 4, 0, 8);
        layout.Children.Add(identity);

        var groups = new StackPanel { Spacing = 12, Margin = new Thickness(2, 4) };
        var groupName = string.Empty;
        StackPanel? currentGroup = null;
        foreach (var item in Navigation)
        {
            if (item.Group != groupName)
            {
                groupName = item.Group;
                currentGroup = new StackPanel { Spacing = 2 };
                var groupLabel = Ui.MutedText(item.Group, 11);
                groupLabel.Margin = new Thickness(12, 0, 0, 4);
                currentGroup.Children.Add(groupLabel);
                groups.Children.Add(currentGroup);
            }
            var button = CreateNavigationButton(item.Id, item.Label);
            currentGroup!.Children.Add(button);
        }

        var navScroll = Ui.Scroll(groups);
        Grid.SetRow(navScroll, 1);
        layout.Children.Add(navScroll);
        _sidebar.Child = layout;
        UpdateNavigationSelection();
    }

    private Button CreateNavigationButton(string id, string label)
    {
        var text = Ui.Text(label);
        var node = new Ellipse
        {
            Fill = Ui.Accent,
            Width = 6,
            Height = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        var item = new Grid { ColumnDefinitions = new ColumnDefinitions("6,*"), ColumnSpacing = 8, Children = { node, text } };
        Grid.SetColumn(text, 1);
        var button = Ui.Button(label);
        button.Content = item;
        button.Tag = id;
        button.MinHeight = 36;
        button.Padding = new Thickness(12, 5);
        button.BorderThickness = new Thickness(0);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Classes.Add("quiet");
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => Navigate(id);
        _navigationItems.Add((button, text, node));
        return button;
    }

    private void UpdateNavigationSelection()
    {
        foreach (var (button, label, node) in _navigationItems)
        {
            var active = Equals(button.Tag, _route);
            button.Classes.Set("selected-navigation", active);
            label.Foreground = active ? Ui.AccentHover : Ui.Muted;
            label.FontWeight = active ? FontWeight.SemiBold : FontWeight.Medium;
            node.Opacity = active ? 1 : 0;
        }
    }

    private Control BuildToolbar()
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        var menu = Ui.Button("Menu");
        _menuButton = menu;
        menu.MinWidth = 48;
        menu.Click += (_, _) =>
        {
            _sidebarOpen = !_sidebarOpen;
            UpdateShellLayout();
        };
        ToolTip.SetTip(menu, "Open navigation");
        Grid.SetColumn(menu, 0);
        grid.Children.Add(menu);

        var user = _user!;
        var pageName = Ui.MutedText(user.Role switch
        {
            UserRole.Teacher => "Teacher workspace",
            UserRole.Student => "Student workspace",
            _ => "Registrar workspace"
        }, 13);
        Grid.SetColumn(pageName, 1);
        grid.Children.Add(pageName);

        var term = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        term.Children.Add(Ui.MutedText("Term", 12));
        _termSelector.MinWidth = 190;
        _termSelector.MaxWidth = 280;
        term.Children.Add(_termSelector);
        Grid.SetColumn(term, 2);
        term.IsVisible = IsAdmin;
        grid.Children.Add(term);

        var account = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
        var username = Ui.Text(user.Username, 13, Ui.Ink, FontWeight.SemiBold);
        username.MaxWidth = 160;
        username.TextWrapping = TextWrapping.NoWrap;
        username.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTip.SetTip(username, user.Username);
        _toolbarUsername = username;
        account.Children.Add(username);
        var logout = Ui.Button("Sign out");
        logout.Click += (_, _) => ShowAuthentication(firstRun: false);
        account.Children.Add(logout);
        Grid.SetColumn(account, 3);
        grid.Children.Add(account);
        return Ui.Card(grid, new Thickness(16, 8));
    }

    private void UpdateShellLayout()
    {
        if (_user is null || _application.ColumnDefinitions.Count < 2)
            return;
        var width = ClientSize.Width > 0 ? ClientSize.Width : Width;
        var narrow = width < 1120;
        _application.ColumnDefinitions[0].Width = new GridLength(narrow && !_sidebarOpen ? 0 : 228);
        _sidebar.IsVisible = !narrow || _sidebarOpen;
        _application.ColumnSpacing = _sidebar.IsVisible ? 16 : 0;
        var compactToolbar = narrow && _sidebarOpen;
        _termSelector.MaxWidth = compactToolbar ? 200 : 280;
        if (_toolbarUsername is not null)
            _toolbarUsername.MaxWidth = compactToolbar ? 96 : 160;
        if (_menuButton is not null)
            _menuButton.IsVisible = narrow;
    }

    private void Navigate(string route)
    {
        if (!Navigation.Any(item => item.Id == route))
            return;
        _route = route;
        _sidebarOpen = false;
        UpdateShellLayout();
        UpdateNavigationSelection();
        RenderCurrentPage();
    }

    private void RenderCurrentPage(bool refreshTermSelector = true)
    {
        if (!Navigation.Any(item => item.Id == _route))
            return;

        try
        {
            _database.CheckSession();
            if (_route == "overview" && refreshTermSelector)
                RefreshTermSelector();
            _pageHost.Content = _route switch
            {
                "overview" => BuildDashboard(),
                "enrollment" => BuildEnrollmentPage(),
                "attendance" => BuildAttendancePage(),
                "exams" => BuildExamsPage(),
                "tuition" => BuildTuitionPage(),
                "salaries" => BuildSalaryPage(),
                "accounts" => BuildAccountsPage(),
                "my-classes" => BuildMyClassesPage(),
                "my-courses" => BuildMyCoursesPage(),
                "my-attendance" => BuildMyCourseDetail(showResults: false),
                "my-results" => BuildMyCourseDetail(showResults: true),
                "my-fees" => BuildMyFeesPage(),
                "settings" => BuildSettingsPage(),
                _ => BuildEntityPage(Catalogue.Entities[_route])
            };
            _status.Text = IsAdmin ? $"{_database.Currency} · Stored on this computer" : "Stored on this computer";
        }
        catch (UnauthorizedAccessException error)
        {
            try
            {
                _database.CheckSession();
                _pageHost.Content = Ui.Banner(error.Message, true);
            }
            catch (UnauthorizedAccessException expired)
            {
                ShowAuthentication(firstRun: false, expired.Message);
            }
        }
    }

    private void RefreshTermSelector()
    {
        var choices = _database.GetChoices(
            "SELECT Id,Name FROM Term WHERE IsArchived=0 ORDER BY CASE Status WHEN 'Active' THEN 0 WHEN 'Upcoming' THEN 1 ELSE 2 END,StartDate DESC");
        _refreshingTermSelector = true;
        _termSelector.Items.Clear();
        foreach (var choice in choices)
            _termSelector.Items.Add(Ui.ChoiceItem(choice.Label, choice.Id));
        if (choices.Count == 0)
            _termSelector.Items.Add(Ui.ChoiceItem("No academic terms", string.Empty));
        var selectedIndex = -1;
        for (var index = 0; index < _termSelector.Items.Count; index++)
        {
            if ((_termSelector.Items[index] as ComboBoxItem)?.Tag?.ToString() == _termId.ToString(CultureInfo.InvariantCulture))
            {
                selectedIndex = index;
                break;
            }
        }
        if (selectedIndex < 0 && _termSelector.Items.Count > 0)
            selectedIndex = 0;
        _termSelector.SelectedIndex = selectedIndex;
        if (long.TryParse(Ui.SelectedId(_termSelector), CultureInfo.InvariantCulture, out var chosen))
            _termId = chosen;
        else
            _termId = 0;
        _refreshingTermSelector = false;
    }

    private Control PageFrame(string title, string description, Control? action, Control content)
    {
        var root = Ui.Vertical(16);
        root.Margin = new Thickness(4, 4, 4, 12);
        var heading = new Grid { ColumnSpacing = 16, Margin = new Thickness(4, 4, 4, 0) };
        heading.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        if (action is not null)
            heading.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        var copy = Ui.Vertical(4);
        copy.Children.Add(Ui.PageTitle(title));
        copy.Children.Add(Ui.Text(description, 13, Ui.CanvasInk));
        Grid.SetColumn(copy, 0);
        heading.Children.Add(copy);
        if (action is not null)
        {
            action.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(action, 1);
            heading.Children.Add(action);
        }
        root.Children.Add(heading);
        root.Children.Add(content);
        return Ui.Scroll(root);
    }

    private Control BuildDashboard()
    {
        var data = _database.GetDashboard(_termId);
        var addStudent = Ui.Button("Register student", primary: true);
        addStudent.Click += async (_, _) => await OpenEntityEditor(Catalogue.Entities["students"]);
        var body = Ui.Vertical();

        var metrics = new Grid { ColumnSpacing = 12 };
        metrics.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        metrics.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        metrics.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        metrics.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        AddMetric(metrics, 0, "Students", data.Students, "students");
        AddMetric(metrics, 1, "Faculty", data.Faculty, "faculty");
        AddMetric(metrics, 2, "Courses", data.Courses, "courses");
        AddMetric(metrics, 3, "Departments", data.Departments, "departments");
        body.Children.Add(Ui.Card(metrics, new Thickness(16)));

        var finance = Ui.Row(
            (BuildBalanceCard("Tuition outstanding", data.TuitionOutstanding, "View student fees", "tuition", inverted: true), 1),
            (BuildBalanceCard("Faculty salaries due", data.SalariesOutstanding, "View salary records", "salaries"), 1));
        finance.ColumnSpacing = 16;
        body.Children.Add(finance);

        var monitoring = BuildOfferingMonitor(data.Offerings);
        var attention = BuildAttentionCard(data.Offerings);
        body.Children.Add(Ui.DashboardRow(monitoring, attention));

        var termDescription = _termId == 0
            ? "Showing the current or next available term. Choose a term in the top bar."
            : _database.GetChoices("SELECT Id,Name FROM Term WHERE IsArchived=0 ORDER BY StartDate DESC")
                .FirstOrDefault(x => x.Id == _termId.ToString(CultureInfo.InvariantCulture))?.Label ?? "Selected academic term";
        return PageFrame("Overview", termDescription, addStudent, body);
    }

    private void AddMetric(Grid grid, int column, string label, int value, string target)
    {
        var metric = Ui.Button(label);
        metric.Content = new StackPanel
        {
            Spacing = 4,
            Children =
            {
                Ui.Figure(value.ToString("N0", CultureInfo.InvariantCulture), 24, strong: true),
                Ui.MutedText(label)
            }
        };
        metric.Classes.Add("well");
        metric.CornerRadius = Ui.WellRadius;
        metric.BorderBrush = Ui.CoreStroke;
        metric.HorizontalAlignment = HorizontalAlignment.Stretch;
        metric.VerticalAlignment = VerticalAlignment.Stretch;
        metric.HorizontalContentAlignment = HorizontalAlignment.Left;
        metric.Padding = new Thickness(16, 10);
        AutomationProperties.SetName(metric, $"{value.ToString("N0", CultureInfo.InvariantCulture)} {label}");
        metric.Click += (_, _) => Navigate(target);
        grid.Children.Add(metric);
        Grid.SetColumn(metric, column);
    }

    private Control BuildBalanceCard(string title, decimal value, string link, string route, bool inverted = false)
    {
        var body = Ui.Vertical(6);
        var secondary = inverted ? Ui.MutedOnDark : Ui.Muted;
        body.Children.Add(Ui.Text(title, 13, secondary, FontWeight.SemiBold));
        var amount = Ui.Figure(Ui.Money(value, _database.Currency), 24, strong: true, color: inverted ? Ui.Sheet : Ui.Ink);
        amount.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(amount);
        body.Children.Add(Ui.Text("Across open balances", 12, secondary));
        var button = Ui.Button(link);
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Margin = new Thickness(0, 2, 0, 0);
        button.Click += (_, _) => Navigate(route);
        body.Children.Add(button);
        return Ui.Card(body, new Thickness(20, 16), inverted: inverted);
    }

    private Control BuildOfferingMonitor(IReadOnlyList<DashboardOffering> offerings)
    {
        var body = Ui.Vertical(12);
        body.Children.Add(Ui.SectionTitle("Course progress"));
        body.Children.Add(Ui.MutedText("Enrollment, attendance, and marks for the selected term.", 12));
        var table = new StackPanel { Spacing = 0 };
        var headers = new Grid { ColumnSpacing = 12, MinHeight = 32 };
        foreach (var width in new[] { 1.5, 1.1, 0.65, 0.8, 0.75 })
            headers.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(width, GridUnitType.Star)));
        string[] labels = ["Course", "Instructor", "Enrolled", "Attendance", "Marks"];
        for (var i = 0; i < labels.Length; i++)
        {
            var text = Ui.MutedText(labels[i], 11);
            if (i >= 2)
                text.HorizontalAlignment = HorizontalAlignment.Right;
            headers.Children.Add(text);
            Grid.SetColumn(text, i);
        }
        table.Children.Add(headers);
        table.Children.Add(Ui.Hairline());

        if (offerings.Count == 0)
        {
            var empty = Ui.Vertical(8);
            empty.Margin = new Thickness(4, 12, 4, 4);
            empty.Children.Add(Ui.Text("No course offerings to show", 13, Ui.Ink, FontWeight.SemiBold));
            empty.Children.Add(Ui.MutedText("Create a term, course, and course offering to start tracking enrollment and marks.", 12));
            var create = Ui.Button("Create course offering");
            create.HorizontalAlignment = HorizontalAlignment.Left;
            create.Click += (_, _) => Navigate("offerings");
            empty.Children.Add(create);
            table.Children.Add(empty);
        }
        else
        {
            foreach (var offering in offerings)
            {
                var row = new Grid { ColumnSpacing = 12, MinHeight = 48 };
                foreach (var width in new[] { 1.5, 1.1, 0.65, 0.8, 0.75 })
                    row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(width, GridUnitType.Star)));
                AddTableCell(row, 0, offering.CourseCode, 12, bold: true);
                AddTableCell(row, 1, offering.FacultyName, 11);
                AddTableCell(row, 2, offering.EnrollmentCount.ToString(CultureInfo.InvariantCulture), 12, numeric: true);
                AddTableCell(row, 3, offering.AttendanceDays.ToString(CultureInfo.InvariantCulture) + " days", 11, numeric: true);
                AddTableCell(row, 4, $"{offering.MarksEntered}/{offering.MarksExpected}", 11, numeric: true);
                table.Children.Add(row);
                table.Children.Add(Ui.Hairline());
            }
        }
        body.Children.Add(Ui.Table(table));
        var footer = Ui.Button("View course offerings");
        footer.HorizontalAlignment = HorizontalAlignment.Left;
        footer.Click += (_, _) => Navigate("offerings");
        body.Children.Add(footer);
        return Ui.Card(body);
    }

    private Control BuildAttentionCard(IReadOnlyList<DashboardOffering> offerings)
    {
        var body = Ui.Vertical(6);
        body.Children.Add(Ui.SectionTitle("Academic records"));
        body.Children.Add(Ui.MutedText("Complete the next step for your term.", 12));
        var withoutFaculty = offerings.Count(x => x.FacultyName == "Unassigned");
        var withoutMarks = offerings.Count(x => x.EnrollmentCount > 0 && (x.MarksExpected == 0 || x.MarksEntered < x.MarksExpected));
        var items = new[]
        {
            ("Unassigned instructors", withoutFaculty, "offerings"),
            ("Courses with marks to enter", withoutMarks, "exams")
        };
        var counts = Ui.Vertical(0);
        foreach (var (label, count, route) in items)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            var labelButton = Ui.Button(label);
            labelButton.Classes.Add("quiet");
            labelButton.BorderThickness = new Thickness(0);
            labelButton.MinHeight = 36;
            labelButton.Padding = new Thickness(4, 6);
            labelButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            labelButton.HorizontalContentAlignment = HorizontalAlignment.Left;
            labelButton.Content = Ui.Text(label);
            AutomationProperties.SetName(labelButton, label);
            labelButton.Click += (_, _) => Navigate(route);
            row.Children.Add(labelButton);
            var countText = Ui.Figure(count.ToString(CultureInfo.InvariantCulture), 13, true);
            row.Children.Add(countText);
            Grid.SetColumn(countText, 1);
            if (counts.Children.Count > 0)
                counts.Children.Add(Ui.Hairline());
            counts.Children.Add(row);
        }
        body.Children.Add(Ui.Well(counts, new Thickness(10, 4)));

        var quickActions = Ui.SectionTitle("Quick actions");
        quickActions.Margin = new Thickness(0, 4, 0, 0);
        body.Children.Add(quickActions);
        foreach (var (label, route) in new[]
                 {
                     ("Enroll a student in a course", "enrollment"),
                     ("Record attendance", "attendance"),
                     ("Record a tuition charge", "tuition"),
                     ("Enter exam marks", "exams")
                 })
        {
            var action = Ui.Button(label);
            action.MinHeight = 36;
            action.Padding = new Thickness(12, 6);
            action.HorizontalAlignment = HorizontalAlignment.Stretch;
            action.Click += (_, _) => Navigate(route);
            body.Children.Add(action);
        }
        return Ui.Card(body, new Thickness(20, 16));
    }

    private void AddTableCell(Grid grid, int column, string value, double fontSize = 13, bool bold = false, bool numeric = false)
    {
        var text = numeric
            ? Ui.Figure(value, fontSize, bold)
            : Ui.Text(value, fontSize, Ui.Ink, bold ? FontWeight.Medium : FontWeight.Normal);
        if (numeric)
            text.HorizontalAlignment = HorizontalAlignment.Right;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.TextWrapping = TextWrapping.NoWrap;
        ToolTip.SetTip(text, value);
        grid.Children.Add(text);
        Grid.SetColumn(text, column);
    }

    private Control BuildEntityPage(EntityDefinition definition)
    {
        var create = Ui.Button($"Add {definition.Label.TrimEnd('s').ToLowerInvariant()}", primary: true);
        create.Click += async (_, _) => await OpenEntityEditor(definition);
        var body = Ui.Vertical(16);
        var search = Ui.SearchInput($"Search {definition.Label.ToLowerInvariant()}");
        var archive = Ui.Select(
            [new Choice("Active records", "Active records"), new Choice("Archived", "Archived"), new Choice("All records", "All records")],
            selectedId: _archiveMode);
        archive.Width = 158;
        var hasDepartmentFilter = definition.Id is "faculty" or "programs" or "courses" or "offerings";
        var departmentFilter = hasDepartmentFilter
            ? Ui.Select([new Choice("", "All departments"), .. _database.GetChoices("SELECT Id,Code || ' · ' || Name FROM Department WHERE IsArchived=0 ORDER BY Code")])
            : null;
        var termFilter = definition.Id == "offerings"
            ? Ui.Select([new Choice("", "All terms"), .. _database.GetChoices("SELECT Id,Name FROM Term WHERE IsArchived=0 ORDER BY StartDate DESC")])
            : null;
        if (departmentFilter is not null)
            departmentFilter.Width = 176;
        if (termFilter is not null)
            termFilter.Width = 164;
        var searchButton = Ui.Button("Search");
        var filters = new List<Control>();
        if (departmentFilter is not null)
            filters.Add(departmentFilter);
        if (termFilter is not null)
            filters.Add(termFilter);
        filters.Add(archive);
        body.Children.Add(Ui.FilterBar(search, searchButton, filters.ToArray()));

        var rowsHost = Ui.Vertical(8);
        void LoadRows()
        {
            _archiveMode = Ui.SelectedId(archive) is { Length: > 0 } id ? id : "Active records";
            var rows = _database.ListEntity(definition, search.Text ?? string.Empty, _archiveMode,
                ParseOptionalId(departmentFilter), ParseOptionalId(termFilter));
            rowsHost.Children.Clear();
            var count = Ui.MutedText(rows.Count == 300 ? "First 300 matching records" : $"{rows.Count} {(rows.Count == 1 ? "record" : "records")}", 12);
            rowsHost.Children.Add(count);
            if (rows.Count == 0)
            {
                var empty = Ui.Vertical(12);
                empty.Children.Add(Ui.Text(search.Text?.Length > 0 ? "No matching records" : $"No {definition.Label.ToLowerInvariant()} yet", 15, Ui.Ink, FontWeight.Medium));
                empty.Children.Add(Ui.MutedText(search.Text?.Length > 0 ? "Try another search or change the record filter." : $"Add a {definition.Label.TrimEnd('s').ToLowerInvariant()} to begin.", 12));
                var add = Ui.Button($"Add {definition.Label.TrimEnd('s').ToLowerInvariant()}");
                add.HorizontalAlignment = HorizontalAlignment.Left;
                add.Click += async (_, _) => await OpenEntityEditor(definition);
                empty.Children.Add(add);
                rowsHost.Children.Add(Ui.Well(empty));
                return;
            }

            var table = new StackPanel { Spacing = 0 };
            table.Children.Add(BuildRecordHeader(definition.Columns));
            table.Children.Add(Ui.Hairline());
            foreach (var record in rows)
            {
                table.Children.Add(BuildEntityRow(definition, record));
                table.Children.Add(Ui.Hairline());
            }
            rowsHost.Children.Add(Ui.Table(table, 700));
        }

        searchButton.Click += (_, _) => LoadRows();
        archive.SelectionChanged += (_, _) => LoadRows();
        if (departmentFilter is not null)
            departmentFilter.SelectionChanged += (_, _) => LoadRows();
        if (termFilter is not null)
            termFilter.SelectionChanged += (_, _) => LoadRows();
        search.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
                LoadRows();
        };
        body.Children.Add(Ui.Card(rowsHost, new Thickness(16)));
        LoadRows();
        return PageFrame(definition.Label, $"Search, review, and manage university {definition.Label.ToLowerInvariant()}.", create, body);
    }

    private static Grid RecordGrid(int count, double? actionsWidth = null)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        for (var i = 0; i < count; i++)
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        if (actionsWidth is not null)
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(actionsWidth.Value)));
        return grid;
    }

    private Grid BuildRecordHeader(IReadOnlyList<RecordColumn> columns, double? actionsWidth = 228)
    {
        var grid = RecordGrid(columns.Count, actionsWidth);
        grid.MinHeight = 36;
        for (var index = 0; index < columns.Count; index++)
        {
            var header = Ui.MutedText(columns[index].Label, 11);
            if (columns[index].Numeric)
                header.HorizontalAlignment = HorizontalAlignment.Right;
            grid.Children.Add(header);
            Grid.SetColumn(header, index);
        }
        if (actionsWidth is not null)
        {
            var actions = Ui.MutedText("Actions", 11);
            actions.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(actions, columns.Count);
            grid.Children.Add(actions);
        }
        return grid;
    }

    private Control BuildEntityRow(EntityDefinition definition, EntityRecord record)
    {
        var row = RecordGrid(definition.Columns.Count, 228);
        row.MinHeight = 48;
        for (var index = 0; index < definition.Columns.Count; index++)
        {
            var column = definition.Columns[index];
            var value = record.Values.GetValueOrDefault(column.Name, "—");
            AddTableCell(row, index, value, numeric: column.Numeric);
        }

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right };
        var edit = Ui.Button("Edit");
        edit.MinWidth = 52;
        edit.Click += async (_, _) => await OpenEntityEditor(definition, record.Id);
        actions.Children.Add(edit);
        var archive = Ui.Button(record.IsArchived ? "Restore" : "Archive");
        archive.MinWidth = 72;
        archive.Click += (_, _) => ToggleArchive(definition, record);
        actions.Children.Add(archive);
        var delete = Ui.Button("Delete", destructive: true);
        delete.MinWidth = 60;
        delete.Click += async (_, _) => await DeleteRecord(definition, record);
        actions.Children.Add(delete);
        row.Children.Add(actions);
        Grid.SetColumn(actions, definition.Columns.Count);
        return row;
    }

    private async Task OpenEntityEditor(EntityDefinition definition, long? id = null)
    {
        try
        {
            var editor = new EntityEditorWindow(_database, definition, id);
            await editor.ShowDialog(this);
            RenderCurrentPage();
        }
        catch (Exception exception)
        {
            await ShowMessage("Could not open the record", EntityEditorWindow.FriendlyError(exception));
        }
    }

    private void ToggleArchive(EntityDefinition definition, EntityRecord record)
    {
        try
        {
            _database.SetArchived(definition, record.Id, !record.IsArchived);
            RenderCurrentPage();
        }
        catch (Exception exception)
        {
            _ = ShowMessage("Could not update record", EntityEditorWindow.FriendlyError(exception));
        }
    }

    private async Task DeleteRecord(EntityDefinition definition, EntityRecord record)
    {
        if (!await AskConfirmation("Delete record?", $"Permanently delete this {definition.Label.TrimEnd('s').ToLowerInvariant()} record?"))
            return;
        try
        {
            _database.DeleteEntity(definition, record.Id);
            RenderCurrentPage();
        }
        catch (Exception exception)
        {
            await ShowMessage("Record could not be deleted", EntityEditorWindow.FriendlyError(exception) + " You can archive the record to keep its history.");
        }
    }

    private Control BuildEnrollmentPage()
    {
        var body = Ui.Vertical(16);
        var students = Ui.Select(_database.GetChoices("SELECT Id,StudentNumber || ' · ' || FirstName || ' ' || LastName FROM Student WHERE IsArchived=0 ORDER BY LastName,FirstName"));
        var terms = Ui.Select(_database.GetChoices("SELECT Id,Name FROM Term WHERE IsArchived=0 ORDER BY StartDate DESC"));
        var programs = Ui.Select(_database.GetChoices("SELECT Id,Code || ' · ' || Name FROM Program WHERE IsArchived=0 ORDER BY Code"));
        var offerings = Ui.Select(_database.GetChoices("SELECT O.Id,C.Code || ' · ' || C.Name || ' / ' || T.Name FROM CourseOffering O JOIN Course C ON C.Id=O.CourseId JOIN Term T ON T.Id=O.TermId WHERE O.IsArchived=0 ORDER BY T.StartDate DESC,C.Code"));
        var fields = Ui.Row(
            (Ui.Field("Student", students), 1),
            (Ui.Field("Academic term", terms), 1));
        var secondRow = Ui.Row(
            (Ui.Field("Program", programs), 1),
            (Ui.Field("Course offering", offerings, "The course must belong to the selected term and program department."), 1));
        var error = Ui.Feedback(Ui.Danger);
        var add = Ui.Button("Enroll student", primary: true);
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Click += (_, _) =>
        {
            try
            {
                _database.EnrollStudent(RequiredId(students, "student"), RequiredId(terms, "term"),
                    RequiredId(programs, "program"), RequiredId(offerings, "course offering"));
                error.Foreground = Ui.SuccessInk;
                error.Text = "The student has been enrolled in the course.";
                RenderCurrentPage();
            }
            catch (Exception exception)
            {
                error.Foreground = Ui.Danger;
                error.Text = EntityEditorWindow.FriendlyError(exception);
            }
        };
        var form = Ui.Vertical(14);
        form.Children.Add(Ui.SectionTitle("Add an enrollment"));
        form.Children.Add(fields);
        form.Children.Add(secondRow);
        form.Children.Add(error);
        form.Children.Add(add);
        body.Children.Add(Ui.Card(form));

        var search = Ui.SearchInput("Search student, course, or term");
        var searchButton = Ui.Button("Search");
        var list = Ui.Vertical(8);
        void LoadRows()
        {
            var rows = _database.ListEnrollments(search.Text ?? string.Empty);
            list.Children.Clear();
            list.Children.Add(Ui.MutedText($"{rows.Count} {(rows.Count == 1 ? "enrollment" : "enrollments")}", 12));
            if (rows.Count == 0)
            {
                list.Children.Add(Ui.Banner("No enrollments yet. Choose a student, term, program, and course offering above."));
                return;
            }
            var columns = new[] { "Student ID", "Student", "Program", "Term", "Course", "Instructor", "Enrolled" };
            var table = new StackPanel();
            table.Children.Add(BuildRecordHeader(columns.Select(x => new RecordColumn(x, x)).ToArray(), actionsWidth: null));
            table.Children.Add(Ui.Hairline());
            foreach (var row in rows)
            {
                table.Children.Add(BuildLedgerRow(row.Values, columns.Length));
                table.Children.Add(Ui.Hairline());
            }
            list.Children.Add(Ui.Table(table, 900));
        }
        searchButton.Click += (_, _) => LoadRows();
        search.KeyDown += (_, args) => { if (args.Key == Key.Enter) LoadRows(); };
        body.Children.Add(Ui.FilterBar(search, searchButton));
        body.Children.Add(Ui.Card(list, new Thickness(16)));
        LoadRows();
        return PageFrame("Enrollment", "Assign students to programs and course offerings for each academic term.", null, body);
    }

    private Control BuildAttendancePage()
    {
        var classes = _database.GetClassOfferings();
        var offerings = ClassSelector(classes, _attendanceOfferingId);
        var date = Ui.Input("YYYY-MM-DD", Ui.CurrentDate);
        var roster = new StackPanel { Spacing = 0 };
        var summary = new StackPanel { Spacing = 8 };
        var feedback = Ui.Feedback(Ui.SuccessInk);
        var body = Ui.Vertical(16);
        var statusOptions = new[]
        {
            new Choice("Unrecorded", "Unrecorded"), new Choice("Present", "Present"),
            new Choice("Late", "Late"), new Choice("Absent", "Absent"), new Choice("Excused", "Excused")
        };
        void LoadRoster()
        {
            roster.Children.Clear();
            summary.Children.Clear();
            feedback.Text = string.Empty;
            var offeringId = SelectedIdOrZero(offerings);
            _attendanceOfferingId = offeringId;
            var course = classes.FirstOrDefault(item => item.Id == offeringId);
            if (course is null)
            {
                roster.Children.Add(Ui.Banner(IsAdmin ? "Create a course offering before recording attendance." : "You have no assigned course offerings."));
                return;
            }
            var attendanceDate = date.Text ?? string.Empty;
            var canRecord = IsAdmin || course.CanRecord;
            try
            {
                var students = _database.GetAttendance(offeringId, attendanceDate);
                if (students.Count == 0)
                {
                    roster.Children.Add(Ui.Banner("This offering has no enrolled students yet."));
                    RenderAttendanceSummary(summary, offeringId);
                    return;
                }

                var entries = new List<(AttendanceEntry Student, ComboBox Status)>();
                foreach (var student in students)
                {
                    var selector = Ui.Select(statusOptions, student.Status);
                    selector.MinWidth = 138;
                    selector.IsEnabled = canRecord;
                    entries.Add((student, selector));
                }
                var header = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(190)) }, MinHeight = 36 };
                header.Children.Add(Ui.MutedText("Student", 11));
                var statusLabel = Ui.MutedText("Attendance status", 11);
                Grid.SetColumn(statusLabel, 1);
                header.Children.Add(statusLabel);
                roster.Children.Add(header);
                roster.Children.Add(Ui.Hairline());

                foreach (var (student, selector) in entries)
                {
                    var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(new GridLength(190)) }, MinHeight = 54 };
                    var identity = new StackPanel { Spacing = 1 };
                    identity.Children.Add(Ui.Text(student.StudentName, 13, Ui.Ink, FontWeight.Medium));
                    identity.Children.Add(Ui.MutedText(student.StudentNumber, 11));
                    row.Children.Add(identity);
                    Grid.SetColumn(selector, 1);
                    row.Children.Add(selector);
                    roster.Children.Add(row);
                    roster.Children.Add(Ui.Hairline());
                }

                var save = Ui.Button("Save attendance", primary: true);
                save.HorizontalAlignment = HorizontalAlignment.Left;
                save.Click += (_, _) =>
                {
                    try
                    {
                        if (date.Text != attendanceDate)
                            throw new InvalidOperationException("Load the roster for the selected date before saving.");
                        var records = entries.ToDictionary(x => x.Student.StudentId, x => Ui.SelectedId(x.Status));
                        _database.SaveAttendance(offeringId, attendanceDate, records);
                        feedback.Foreground = Ui.SuccessInk;
                        feedback.Text = "Attendance saved for this date.";
                        RenderAttendanceSummary(summary, offeringId);
                    }
                    catch (Exception exception)
                    {
                        feedback.Foreground = Ui.Danger;
                        feedback.Text = EntityEditorWindow.FriendlyError(exception);
                    }
                };
                if (canRecord)
                    roster.Children.Add(new Border { Margin = new Thickness(0, 14, 0, 0), Child = save });
                else
                    roster.Children.Add(Ui.MutedText("Attendance is read-only for this course offering.", 12));
                RenderAttendanceSummary(summary, offeringId);
            }
            catch (Exception exception)
            {
                roster.Children.Add(Ui.Banner(EntityEditorWindow.FriendlyError(exception), true));
            }
        }

        var load = Ui.Button("Load roster");
        load.Click += (_, _) => LoadRoster();
        offerings.SelectionChanged += (_, _) => LoadRoster();
        var controls = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,*,Auto"), ColumnSpacing = 12 };
        var offeringField = Ui.Field("Course offering", offerings);
        var dateField = Ui.Field("Attendance date", date, "Use YYYY-MM-DD.");
        Grid.SetColumn(dateField, 1);
        Grid.SetColumn(load, 2);
        load.VerticalAlignment = VerticalAlignment.Top;
        load.Margin = new Thickness(0, 24, 0, 0);
        controls.Children.Add(offeringField);
        controls.Children.Add(dateField);
        controls.Children.Add(load);
        var card = Ui.Vertical(12);
        card.Children.Add(controls);
        card.Children.Add(Ui.MutedText("Present and late count as attended. Excused and unrecorded entries are excluded from attendance rates.", 12));
        card.Children.Add(feedback);
        card.Children.Add(Ui.Well(roster, new Thickness(12, 8)));
        body.Children.Add(Ui.Card(card));
        body.Children.Add(Ui.Card(summary));
        LoadRoster();
        return PageFrame("Attendance", "Mark each enrolled student once per course and date.", null, body);
    }

    private void RenderAttendanceSummary(StackPanel host, long offeringId)
    {
        host.Children.Clear();
        var summary = _database.GetAttendanceSummary(offeringId);
        host.Children.Add(Ui.SectionTitle("Attendance totals"));
        host.Children.Add(Ui.MutedText("The rate uses present, late, and absent records. Excused and unrecorded days are excluded.", 12));
        var labels = new[] { "Student ID", "Student", "Present", "Late", "Absent", "Excused", "Attendance rate" };
        var columns = labels.Select((label, index) => new RecordColumn(label, label, index >= 2)).ToArray();
        var table = Ui.Vertical(0);
        table.Children.Add(BuildRecordHeader(columns, actionsWidth: null));
        table.Children.Add(Ui.Hairline());
        var numericColumns = new HashSet<int> { 2, 3, 4, 5, 6 };
        foreach (var item in summary)
        {
            table.Children.Add(BuildLedgerRow([item.StudentNumber, item.StudentName,
                item.Present.ToString(CultureInfo.InvariantCulture), item.Late.ToString(CultureInfo.InvariantCulture),
                item.Absent.ToString(CultureInfo.InvariantCulture), item.Excused.ToString(CultureInfo.InvariantCulture), item.Rate],
                labels.Length, numericColumns: numericColumns));
            table.Children.Add(Ui.Hairline());
        }
        if (summary.Count == 0)
            table.Children.Add(Ui.MutedText("Attendance totals will appear once students are enrolled.", 12));
        host.Children.Add(Ui.Table(table, 650));
    }

    private Control BuildExamsPage()
    {
        var classes = _database.GetClassOfferings();
        var offerings = ClassSelector(classes, _examOfferingId);
        var offeringId = SelectedIdOrZero(offerings);
        _examOfferingId = offeringId;
        var course = classes.FirstOrDefault(item => item.Id == offeringId);
        var canManage = course is not null && (IsAdmin || course.CanManageExams);
        var canRecord = course is not null && (IsAdmin || course.CanRecord);
        offerings.SelectionChanged += (_, _) =>
        {
            _examOfferingId = SelectedIdOrZero(offerings);
            RenderCurrentPage();
        };

        var body = Ui.Vertical(16);
        body.Children.Add(Ui.Card(Ui.Field("Course offering", offerings), new Thickness(16)));
        if (course is null)
        {
            body.Children.Add(Ui.Banner(IsAdmin ? "Create a course offering before adding exams." : "You have no assigned course offerings."));
            return PageFrame("Exams & results", "Review exams and calculated grades by course offering.", null, body);
        }
        if (!canManage)
            body.Children.Add(Ui.Banner("Exams and marks are read-only for this course offering."));
        else if (!canRecord)
            body.Children.Add(Ui.Banner("Marks can be recorded when the term becomes active."));

        var error = Ui.Feedback(Ui.Danger);
        var examName = Ui.Input("For example, Midterm examination");
        var examDate = Ui.Input("YYYY-MM-DD", Ui.CurrentDate);
        var examMaximum = Ui.Input("100");
        var examFields = Ui.Row(
            (Ui.Field("Exam name", examName), 1.25),
            (Ui.Field("Date", examDate, "Use YYYY-MM-DD."), 0.75),
            (Ui.Field("Maximum mark", examMaximum), 0.65));
        var addExam = Ui.Button("Add exam", primary: true);
        addExam.HorizontalAlignment = HorizontalAlignment.Left;
        addExam.Click += (_, _) =>
        {
            try
            {
                var maximum = ParseDecimal(examMaximum.Text, "Maximum mark");
                _database.CreateExam(offeringId, examName.Text ?? string.Empty, examDate.Text ?? string.Empty, maximum);
                RenderCurrentPage();
            }
            catch (Exception exception)
            {
                error.Text = EntityEditorWindow.FriendlyError(exception);
            }
        };
        var examForm = Ui.Vertical(12);
        examForm.Children.Add(Ui.SectionTitle("Create an exam"));
        examForm.Children.Add(Ui.MutedText("Each course offering has its own exam list and maximum marks.", 12));
        examForm.Children.Add(examFields);
        examForm.Children.Add(error);
        examForm.Children.Add(addExam);
        if (canManage)
            body.Children.Add(Ui.Card(examForm));

        IReadOnlyList<ExamEntry> exams = offeringId == 0 ? Array.Empty<ExamEntry>() : _database.GetExams(offeringId);
        var examChoices = exams.Select(x => new Choice(x.Id.ToString(CultureInfo.InvariantCulture), $"{x.Name} · max {x.MaximumMark:0.##}")).ToArray();
        var examPicker = Ui.Select(examChoices);
        IReadOnlyList<Choice> enrolled = offeringId == 0 ? Array.Empty<Choice>() : _database.GetEnrolledStudents(offeringId);
        var studentPicker = Ui.Select(enrolled);
        var markInput = Ui.Input("0");
        var markError = Ui.Feedback(Ui.Danger);
        var saveMark = Ui.Button("Save mark");
        saveMark.Click += (_, _) =>
        {
            try
            {
                if (!long.TryParse(Ui.SelectedId(examPicker), CultureInfo.InvariantCulture, out var examId))
                    throw new InvalidOperationException("Create an exam before entering marks.");
                var studentId = RequiredId(studentPicker, "student");
                _database.SaveMark(examId, studentId, ParseDecimal(markInput.Text, "Mark"));
                markError.Foreground = Ui.SuccessInk;
                markError.Text = "Mark saved. Results update automatically.";
                RenderCurrentPage();
            }
            catch (Exception exception)
            {
                markError.Foreground = Ui.Danger;
                markError.Text = EntityEditorWindow.FriendlyError(exception);
            }
        };
        var markForm = Ui.Vertical(12);
        markForm.Children.Add(Ui.SectionTitle("Enter or update a mark"));
        markForm.Children.Add(Ui.MutedText("Only students enrolled in this course can receive marks.", 12));
        markForm.Children.Add(Ui.Row((Ui.Field("Exam", examPicker), 1.2), (Ui.Field("Student", studentPicker), 1.3), (Ui.Field("Mark", markInput), 0.45)));
        markForm.Children.Add(markError);
        markForm.Children.Add(saveMark);
        if (canRecord)
            body.Children.Add(Ui.Card(markForm));

        var examList = new StackPanel { Spacing = 0 };
        foreach (var exam in exams)
        {
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(new GridLength(canManage ? 142 : 0)) }, ColumnSpacing = 8, MinHeight = 48 };
            AddTableCell(row, 0, exam.Name, bold: true);
            var date = Ui.MutedText(exam.ExamDate, 12);
            Grid.SetColumn(date, 1);
            row.Children.Add(date);
            var maximum = Ui.Figure($"/ {exam.MaximumMark:0.##}", 12);
            maximum.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(maximum, 2);
            row.Children.Add(maximum);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Right };
            var edit = Ui.Button("Edit");
            edit.MinWidth = 62;
            edit.Click += async (_, _) => await EditExam(exam);
            actions.Children.Add(edit);
            var delete = Ui.Button("Delete", destructive: true);
            delete.MinWidth = 68;
            delete.Click += async (_, _) => await DeleteExam(exam);
            actions.Children.Add(delete);
            Grid.SetColumn(actions, 3);
            if (canManage)
                row.Children.Add(actions);
            examList.Children.Add(row);
            examList.Children.Add(Ui.Hairline());
        }
        if (exams.Count == 0)
            examList.Children.Add(Ui.MutedText("No exams have been added for this offering.", 12));
        body.Children.Add(Ui.Card(new StackPanel
        {
            Spacing = 8,
            Children = { Ui.SectionTitle("Exams"), Ui.Table(examList) }
        }));

        IReadOnlyList<ResultEntry> results = offeringId == 0 ? Array.Empty<ResultEntry>() : _database.GetResults(offeringId);
        var resultRows = new StackPanel { Spacing = 0 };
        var tableHead = BuildRecordHeader(
        [
            new RecordColumn("StudentNumber", "Student ID"), new RecordColumn("StudentName", "Student"),
            new RecordColumn("MarkSummary", "Exam marks"), new RecordColumn("Percentage", "Result", true),
            new RecordColumn("Grade", "Grade", true)
        ], actionsWidth: null);
        resultRows.Children.Add(tableHead);
        resultRows.Children.Add(Ui.Hairline());
        var numericColumns = new HashSet<int> { 3, 4 };
        foreach (var result in results)
        {
            var row = BuildLedgerRow([result.StudentNumber, result.StudentName, result.MarkSummary,
                result.Percentage, result.Grade], 5, numericColumns: numericColumns);
            resultRows.Children.Add(row);
            resultRows.Children.Add(Ui.Hairline());
        }
        if (results.Count == 0)
            resultRows.Children.Add(Ui.MutedText("Results appear after students are enrolled in a course offering.", 12));
        body.Children.Add(Ui.Card(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Ui.SectionTitle("Results"),
                Ui.MutedText("Grades are calculated when every exam has a mark. Students see results after the term is completed.", 12),
                Ui.Table(resultRows, 700)
            }
        }));

        return PageFrame("Exams & results", "Create exams, enter marks, and review calculated grades.", null, body);
    }

    private async Task EditExam(ExamEntry exam)
    {
        var editor = new ExamEditorWindow(_database, exam);
        await editor.ShowDialog(this);
        RenderCurrentPage();
    }

    private async Task DeleteExam(ExamEntry exam)
    {
        if (!await AskConfirmation("Delete exam?", $"Delete {exam.Name} from this course offering? Recorded marks prevent deletion."))
            return;
        try
        {
            _database.DeleteExam(exam.Id);
            RenderCurrentPage();
        }
        catch (Exception exception)
        {
            await ShowMessage("Exam could not be deleted", EntityEditorWindow.FriendlyError(exception));
        }
    }

    private Control BuildTuitionPage()
    {
        var body = Ui.Vertical(16);
        var students = Ui.Select(_database.GetChoices("SELECT Id,StudentNumber || ' · ' || FirstName || ' ' || LastName FROM Student WHERE IsArchived=0 ORDER BY LastName,FirstName"));
        var terms = Ui.Select(_database.GetChoices("SELECT Id,Name FROM Term WHERE IsArchived=0 ORDER BY StartDate DESC"));
        var amount = Ui.Input("0.00");
        var dueDate = Ui.Input("YYYY-MM-DD", Ui.CurrentDate);
        var description = Ui.Input("For example, Spring 2027 tuition");
        var error = Ui.Feedback(Ui.Danger);
        var add = Ui.Button("Add tuition charge", primary: true);
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Click += (_, _) =>
        {
            try
            {
                _database.AddTuitionCharge(RequiredId(students, "student"), RequiredId(terms, "term"),
                    ParseDecimal(amount.Text, "Charge amount"), dueDate.Text ?? string.Empty, description.Text ?? string.Empty);
                RenderCurrentPage();
            }
            catch (Exception exception)
            {
                error.Text = EntityEditorWindow.FriendlyError(exception);
            }
        };
        var form = Ui.Vertical(12);
        form.Children.Add(Ui.SectionTitle("Add a tuition charge"));
        form.Children.Add(Ui.Row((Ui.Field("Student", students), 1.4), (Ui.Field("Term", terms), 1)));
        form.Children.Add(Ui.Row((Ui.Field($"Amount ({_database.Currency})", amount), 0.7),
            (Ui.Field("Due date", dueDate, "Use YYYY-MM-DD."), 0.75), (Ui.Field("Description", description), 1.5)));
        form.Children.Add(error);
        form.Children.Add(add);
        body.Children.Add(Ui.Card(form));

        var search = Ui.SearchInput("Search student or term");
        var find = Ui.Button("Search");
        var rowsHost = Ui.Vertical(8);
        void LoadRows()
        {
            var rows = _database.ListTuition(search.Text ?? string.Empty);
            rowsHost.Children.Clear();
            rowsHost.Children.Add(Ui.MutedText($"{rows.Count} {(rows.Count == 1 ? "tuition charge" : "tuition charges")}", 12));
            if (rows.Count == 0)
            {
                rowsHost.Children.Add(Ui.Banner("No tuition charges yet. Add a charge above to start a payment ledger."));
                return;
            }
            var labels = new[] { "Student ID", "Student", "Term", "Charge", "Due date", "Charged", "Paid", "Balance" };
            rowsHost.Children.Add(BuildFinanceTable(rows, labels, "tuition"));
        }
        find.Click += (_, _) => LoadRows();
        search.KeyDown += (_, args) => { if (args.Key == Key.Enter) LoadRows(); };
        body.Children.Add(Ui.FilterBar(search, find));
        body.Children.Add(Ui.Card(rowsHost, new Thickness(16)));
        LoadRows();
        return PageFrame("Student fees", $"Record tuition charges and payments in {_database.Currency}.", null, body);
    }

    private Control BuildSalaryPage()
    {
        var body = Ui.Vertical(16);
        var faculty = Ui.Select(_database.GetChoices("SELECT Id,FacultyNumber || ' · ' || FirstName || ' ' || LastName FROM Faculty WHERE IsArchived=0 ORDER BY LastName,FirstName"));
        var month = Ui.Input("YYYY-MM", DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture));
        var amount = Ui.Input("0.00");
        var error = Ui.Feedback(Ui.Danger);
        var add = Ui.Button("Add salary due", primary: true);
        add.HorizontalAlignment = HorizontalAlignment.Left;
        add.Click += (_, _) =>
        {
            try
            {
                _database.AddSalaryDue(RequiredId(faculty, "faculty member"), month.Text ?? string.Empty,
                    ParseDecimal(amount.Text, "Salary amount"));
                RenderCurrentPage();
            }
            catch (Exception exception)
            {
                error.Text = EntityEditorWindow.FriendlyError(exception);
            }
        };
        var form = Ui.Vertical(12);
        form.Children.Add(Ui.SectionTitle("Add salary due"));
        form.Children.Add(Ui.Row((Ui.Field("Faculty member", faculty), 1.5),
            (Ui.Field("Salary month", month, "Use YYYY-MM."), 0.7),
            (Ui.Field($"Amount ({_database.Currency})", amount), 0.7)));
        form.Children.Add(error);
        form.Children.Add(add);
        body.Children.Add(Ui.Card(form));

        var search = Ui.SearchInput("Search faculty member or month");
        var find = Ui.Button("Search");
        var rowsHost = Ui.Vertical(8);
        void LoadRows()
        {
            var rows = _database.ListSalaries(search.Text ?? string.Empty);
            rowsHost.Children.Clear();
            rowsHost.Children.Add(Ui.MutedText($"{rows.Count} {(rows.Count == 1 ? "salary record" : "salary records")}", 12));
            if (rows.Count == 0)
            {
                rowsHost.Children.Add(Ui.Banner("No salary records yet. Add a monthly salary due above."));
                return;
            }
            var labels = new[] { "Faculty ID", "Faculty member", "Month", "Due", "Paid", "Balance" };
            rowsHost.Children.Add(BuildFinanceTable(rows, labels, "salary"));
        }
        find.Click += (_, _) => LoadRows();
        search.KeyDown += (_, args) => { if (args.Key == Key.Enter) LoadRows(); };
        body.Children.Add(Ui.FilterBar(search, find));
        body.Children.Add(Ui.Card(rowsHost, new Thickness(16)));
        LoadRows();
        return PageFrame("Faculty salaries", $"Record salary payments and outstanding amounts in {_database.Currency}.", null, body);
    }

    private Control BuildFinanceTable(IReadOnlyList<LedgerRow> rows, IReadOnlyList<string> labels, string source)
    {
        var table = new StackPanel { Spacing = 0 };
        var firstAmount = source == "tuition" ? 5 : 3;
        const double actionsWidth = 190;
        var numericColumns = Enumerable.Range(firstAmount, labels.Count - firstAmount).ToHashSet();
        var columns = labels.Select((label, index) => new RecordColumn(label, label, numericColumns.Contains(index))).ToArray();
        table.Children.Add(BuildRecordHeader(columns, actionsWidth));
        table.Children.Add(Ui.Hairline());
        foreach (var row in rows)
        {
            var values = row.Values.Select((value, index) => numericColumns.Contains(index)
                ? _database.Currency + " " + value
                : value).ToArray();
            var grid = BuildLedgerRow(values, labels.Count, actionsWidth, numericColumns);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Right };
            var history = Ui.Button("History");
            history.MinWidth = 76;
            history.Click += async (_, _) => await OpenPaymentHistory(source, row.Id);
            actions.Children.Add(history);
            var pay = Ui.Button(source == "tuition" ? "Payment" : "Pay");
            pay.MinWidth = 76;
            pay.IsEnabled = row.CanPay;
            pay.Click += async (_, _) => await OpenPayment(source, row);
            actions.Children.Add(pay);
            grid.Children.Add(actions);
            Grid.SetColumn(actions, labels.Count);
            table.Children.Add(grid);
            table.Children.Add(Ui.Hairline());
        }
        return Ui.Table(table, 900);
    }

    private Grid BuildLedgerRow(IReadOnlyList<string> values, int columnCount, double? actionsWidth = null, IReadOnlySet<int>? numericColumns = null)
    {
        var row = RecordGrid(columnCount, actionsWidth);
        row.MinHeight = 48;
        for (var index = 0; index < columnCount; index++)
        {
            var value = index < values.Count ? values[index] : "—";
            AddTableCell(row, index, value, numeric: numericColumns?.Contains(index) == true);
        }
        return row;
    }

    private async Task OpenPayment(string source, LedgerRow row)
    {
        var balanceIndex = source == "tuition" ? 7 : 5;
        var balance = row.Values[balanceIndex];
        var dialog = new PaymentWindow(source == "tuition" ? "Record tuition payment" : "Record salary payment",
            balance, _database.Currency, (amount, date, method, reference) =>
            {
                if (source == "tuition")
                    _database.PayTuition(row.Id, amount, date, method, reference);
                else
                    _database.PaySalary(row.Id, amount, date, method, reference);
            });
        await dialog.ShowDialog(this);
        RenderCurrentPage();
    }

    private async Task OpenPaymentHistory(string source, long ledgerId)
    {
        var history = new PaymentHistoryWindow(_database, source, ledgerId,
            (paymentId, reason) => _database.VoidPayment(source, paymentId, reason));
        await history.ShowDialog(this);
        RenderCurrentPage();
    }

    private Control BuildSettingsPage()
    {
        var body = Ui.Vertical(20);
        var account = Ui.Vertical(14);
        account.Children.Add(Ui.SectionTitle(IsAdmin ? "Administrator account" : "Your account"));
        account.Children.Add(Ui.MutedText($"Signed in as {_user!.Username}.", 13));
        var password = Ui.Button("Change password");
        password.HorizontalAlignment = HorizontalAlignment.Left;
        password.Click += async (_, _) =>
        {
            var window = new PasswordChangeWindow(_database);
            await window.ShowDialog(this);
        };
        account.Children.Add(password);
        body.Children.Add(Ui.Card(account));
        if (!IsAdmin)
            return PageFrame("Settings", "Manage your account password.", null, body);

        var currency = Ui.Input("PKR", _database.Currency);
        currency.MaxLength = 3;
        var currencyStatus = Ui.Feedback(Ui.SuccessInk);
        var saveCurrency = Ui.Button("Save currency code", primary: true);
        saveCurrency.HorizontalAlignment = HorizontalAlignment.Left;
        saveCurrency.Click += (_, _) =>
        {
            try
            {
                _database.ChangeCurrency(currency.Text ?? string.Empty);
                currencyStatus.Foreground = Ui.SuccessInk;
                currencyStatus.Text = "Currency code saved.";
                RenderCurrentPage();
            }
            catch (Exception exception)
            {
                currencyStatus.Foreground = Ui.Danger;
                currencyStatus.Text = EntityEditorWindow.FriendlyError(exception);
            }
        };
        var finance = Ui.Vertical(12);
        finance.Children.Add(Ui.SectionTitle("Currency"));
        finance.Children.Add(Ui.MutedText("Set the currency before adding any fee or salary records. Currency cannot be changed after financial history exists.", 13));
        finance.Children.Add(Ui.Field("Three-letter currency code", currency, "For example, PKR, USD, or GBP."));
        finance.Children.Add(currencyStatus);
        finance.Children.Add(saveCurrency);
        body.Children.Add(Ui.Card(finance));

        var storage = Ui.Vertical(10);
        storage.Children.Add(Ui.SectionTitle("University data"));
        storage.Children.Add(Ui.MutedText("The local database stores university records on this computer. Back up this file when you back up the university data.", 13));
        var path = Ui.Input("Database file", _database.DatabasePath);
        path.IsReadOnly = true;
        storage.Children.Add(Ui.Field("Database file", path));
        body.Children.Add(Ui.Card(storage));
        return PageFrame("Settings", "Manage the local administrator account and university currency.", null, body);
    }

    private static long RequiredId(ComboBox combo, string label)
    {
        if (long.TryParse(Ui.SelectedId(combo), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
            return id;
        throw new InvalidOperationException($"Add or select a {label} first.");
    }

    private static long? ParseOptionalId(ComboBox? combo)
        => combo is not null && long.TryParse(Ui.SelectedId(combo), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value
            : null;

    private static decimal ParseDecimal(string? input, string label)
    {
        if (decimal.TryParse(input, NumberStyles.Number, CultureInfo.CurrentCulture, out var value) ||
            decimal.TryParse(input, NumberStyles.Number, CultureInfo.InvariantCulture, out value))
            return value;
        throw new InvalidOperationException($"Enter a valid {label.ToLowerInvariant()}.");
    }

    private async Task<bool> AskConfirmation(string title, string message)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var prompt = new PromptWindow(title, message, requestText: false, _ => completion.TrySetResult(true));
        prompt.Closed += (_, _) => completion.TrySetResult(false);
        await prompt.ShowDialog(this);
        return await completion.Task;
    }

    private async Task ShowMessage(string title, string message)
    {
        var window = new Window
        {
            Title = title,
            Width = 460,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var close = Ui.Button("Close");
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Click += (_, _) => window.Close();
        var body = Ui.Vertical();
        body.Children.Add(Ui.SectionTitle(title));
        body.Children.Add(Ui.Banner(message, error: true));
        body.Children.Add(close);
        Ui.SetDialogContent(window, body);
        await window.ShowDialog(this);
    }
}

internal sealed class PaymentHistoryWindow : Window
{
    private readonly UniversityDatabase _database;
    private readonly string _source;
    private readonly long _ledgerId;
    private readonly Action<long, string> _voidPayment;
    private readonly StackPanel _rows = new() { Spacing = 0 };

    public PaymentHistoryWindow(UniversityDatabase database, string source, long ledgerId, Action<long, string> voidPayment)
    {
        _database = database;
        _source = source;
        _ledgerId = ledgerId;
        _voidPayment = voidPayment;
        Title = "Payment history";
        Width = 760;
        MinWidth = 600;
        MaxHeight = 680;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var body = Ui.Vertical(12);
        body.Children.Add(Ui.PageTitle("Payment history"));
        body.Children.Add(Ui.MutedText("Voided payments remain visible and do not reduce the balance.", 12));
        body.Children.Add(Ui.Table(_rows, 590));
        var close = Ui.Button("Close");
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Click += (_, _) => Close();
        body.Children.Add(close);
        Ui.SetDialogContent(this, body);
        Reload();
    }

    private void Reload()
    {
        _rows.Children.Clear();
        var payments = _database.GetPaymentHistory(_source, _ledgerId);
        if (payments.Count == 0)
        {
            _rows.Children.Add(Ui.Banner("No payments have been recorded for this item."));
            return;
        }
        foreach (var payment in payments)
        {
            var row = new Grid { ColumnSpacing = 9, MinHeight = 50 };
            row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1.1, GridUnitType.Star)));
            row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(0.85, GridUnitType.Star)));
            row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(0.9, GridUnitType.Star)));
            row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
            row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(0.8, GridUnitType.Star)));
            row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(100)));
            for (var index = 0; index < 5; index++)
            {
                var value = index == 1 ? _database.Currency + " " + payment.Values[index] : payment.Values[index];
                var text = index == 1 ? Ui.Figure(value, 12) : Ui.Text(value, 12, payment.Values[index] == "Voided" ? Ui.Danger : Ui.Ink);
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                text.TextWrapping = TextWrapping.NoWrap;
                if (index == 1)
                    text.HorizontalAlignment = HorizontalAlignment.Right;
                ToolTip.SetTip(text, value);
                row.Children.Add(text);
                Grid.SetColumn(text, index);
            }
            var action = Ui.Button("Void", destructive: true);
            action.MinWidth = 62;
            action.IsEnabled = payment.CanVoid;
            action.Click += async (_, _) => await Void(payment.Id);
            Grid.SetColumn(action, 5);
            row.Children.Add(action);
            _rows.Children.Add(row);
            if (payment.Values[5].Length > 0)
                _rows.Children.Add(Ui.MutedText("Reason · " + payment.Values[5], 12));
            _rows.Children.Add(Ui.Hairline());
        }
    }

    private async Task Void(long paymentId)
    {
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var prompt = new PromptWindow("Void payment", "Enter why this payment is being voided. The original record will remain in the history.", true,
            value => completion.TrySetResult(value));
        prompt.Closed += (_, _) => completion.TrySetResult(null);
        await prompt.ShowDialog(this);
        var reason = await completion.Task;
        if (reason is null)
            return;
        try
        {
            _voidPayment(paymentId, reason);
            Reload();
        }
        catch (Exception exception)
        {
            var message = new Window
            {
                Title = "Payment could not be voided",
                Width = 420,
                SizeToContent = SizeToContent.Height
            };
            Ui.SetDialogContent(message, Ui.Banner(EntityEditorWindow.FriendlyError(exception), true));
            await message.ShowDialog(this);
        }
    }
}
