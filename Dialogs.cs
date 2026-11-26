using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace UniversityManagementSystem;

internal sealed class EntityEditorWindow : Window
{
    private readonly UniversityDatabase _database;
    private readonly EntityDefinition _definition;
    private readonly long? _id;
    private readonly Dictionary<string, Control> _inputs = new(StringComparer.Ordinal);
    private readonly TextBlock _error;

    public EntityEditorWindow(UniversityDatabase database, EntityDefinition definition, long? id)
    {
        _database = database;
        _definition = definition;
        _id = id;
        Title = id is null ? $"Add {definition.Label.TrimEnd('s')}" : $"Edit {definition.Label.TrimEnd('s')}";
        Width = 570;
        MinWidth = 480;
        MaxHeight = 840;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.Sheet;

        var existing = id is null ? new Dictionary<string, string>() : database.GetEntity(definition, id.Value);
        var body = Ui.Vertical(18);
        body.Children.Add(Ui.PageTitle(Title));
        body.Children.Add(Ui.MutedText(id is null ? $"Add a record to {definition.Label.ToLowerInvariant()}." : "Update the saved details.", 13));

        foreach (var field in definition.Fields)
        {
            Control input;
            if (field.Kind is FieldKind.Select or FieldKind.TextSelect)
                input = Ui.Select(database.GetChoices(field.OptionsSql), existing.GetValueOrDefault(field.Name), allowEmpty: !field.Required);
            else
                input = Ui.Input(field.Hint ?? field.Label, existing.GetValueOrDefault(field.Name));

            if (input is TextBox textBox && field.Kind == FieldKind.Integer)
                textBox.Text = existing.GetValueOrDefault(field.Name);

            _inputs[field.Name] = input;
            body.Children.Add(Ui.Field(field.Label + (field.Required ? "" : " (optional)"), input, field.Kind == FieldKind.Date ? "Use YYYY-MM-DD." : field.Hint));
        }

        _error = Ui.Text(string.Empty, 13, Ui.Danger);
        var buttonRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = Ui.Button("Cancel");
        cancel.Click += (_, _) => Close();
        var save = Ui.Button(id is null ? "Add record" : "Save changes", primary: true);
        save.Click += (_, _) => Save();
        buttonRow.Children.Add(cancel);
        buttonRow.Children.Add(save);

        body.Children.Add(_error);
        body.Children.Add(buttonRow);
        Content = Ui.Scroll(new Border { Child = body, Padding = new Avalonia.Thickness(28), Background = Ui.Sheet });
    }

    private void Save()
    {
        try
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (key, input) in _inputs)
                values[key] = input switch
                {
                    TextBox text => text.Text ?? string.Empty,
                    ComboBox combo => Ui.SelectedId(combo),
                    _ => string.Empty
                };

            _database.SaveEntity(_definition, _id, values);
            Close(true);
        }
        catch (Exception exception)
        {
            _error.Text = FriendlyError(exception);
        }
    }

    internal static string FriendlyError(Exception exception)
    {
        if (exception is Microsoft.Data.Sqlite.SqliteException sqlite)
        {
            return sqlite.SqliteErrorCode switch
            {
                19 => "A matching ID or code already exists, or this record conflicts with a linked record.",
                787 => "This selection is no longer available. Refresh the list and try again.",
                _ => "The record could not be saved. Check the values and try again."
            };
        }
        return exception.Message;
    }
}

internal sealed class LoginPanel : Border
{
    private readonly UniversityDatabase _database;
    private readonly Action<string> _signedIn;
    private readonly TextBox _username;
    private readonly TextBox? _currency;
    private readonly TextBox _password;
    private readonly TextBox? _confirm;
    private readonly TextBlock _error;

    public LoginPanel(UniversityDatabase database, bool isFirstRun, Action<string> signedIn)
    {
        _database = database;
        _signedIn = signedIn;
        Background = Ui.Sheet;
        BorderBrush = Ui.Border;
        BorderThickness = new Avalonia.Thickness(1);
        CornerRadius = new Avalonia.CornerRadius(12);
        Padding = new Avalonia.Thickness(32);
        MaxWidth = 480;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;

        var form = Ui.Vertical(16);
        var identity = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 13, Margin = new Avalonia.Thickness(0, 0, 0, 6) };
        identity.Children.Add(new Border
        {
            Child = Ui.Text("U", 19, Ui.Accent, FontWeight.SemiBold),
            Width = 42,
            Height = 42,
            BorderBrush = Ui.Border,
            BorderThickness = new Avalonia.Thickness(1),
            CornerRadius = new Avalonia.CornerRadius(8),
            Background = Ui.Sheet,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        identity.Children.Add(new StackPanel
        {
            Spacing = 1,
            Children = { Ui.Text("University", 15, Ui.Ink, FontWeight.SemiBold), Ui.MutedText("Registrar workspace", 12) }
        });
        form.Children.Add(identity);
        form.Children.Add(Ui.PageTitle(isFirstRun ? "Create your account" : "Sign in"));
        form.Children.Add(Ui.MutedText(isFirstRun ? "Set up the administrator account for this computer." : "Sign in to manage university records.", 13));

        _username = Ui.Input("Administrator username");
        _username.MaxLength = 64;
        form.Children.Add(Ui.Field("Username", _username));

        if (isFirstRun)
        {
            _currency = Ui.Input("PKR");
            _currency.MaxLength = 3;
            _currency.Text = "PKR";
            form.Children.Add(Ui.Field("Currency code", _currency, "A three-letter code used for all fees and salaries."));
        }
        else
            _currency = null;

        _password = Ui.PasswordInput(isFirstRun ? "At least 10 characters" : "Password");
        form.Children.Add(Ui.Field("Password", _password));

        if (isFirstRun)
        {
            _confirm = Ui.PasswordInput("Repeat password");
            form.Children.Add(Ui.Field("Confirm password", _confirm));
        }
        else
            _confirm = null;

        _error = Ui.Text(string.Empty, 13, Ui.Danger);
        form.Children.Add(_error);
        var submit = Ui.Button(isFirstRun ? "Create account" : "Sign in", primary: true);
        submit.HorizontalAlignment = HorizontalAlignment.Stretch;
        submit.Click += (_, _) => Submit(isFirstRun);
        form.Children.Add(submit);
        form.Children.Add(Ui.MutedText("Your records are stored on this computer.", 12));
        Child = form;

        _password.KeyDown += (_, args) =>
        {
            if (args.Key == Avalonia.Input.Key.Enter)
                Submit(isFirstRun);
        };
    }

    private void Submit(bool isFirstRun)
    {
        try
        {
            var password = _password.Text ?? string.Empty;
            if (isFirstRun)
            {
                if (password != (_confirm?.Text ?? string.Empty))
                    throw new InvalidOperationException("The passwords do not match.");
                _database.CreateAdministrator(_username.Text ?? string.Empty, password, _currency?.Text ?? "PKR");
                _signedIn((_username.Text ?? string.Empty).Trim());
                return;
            }

            var username = _database.VerifyLogin(_username.Text ?? string.Empty, password);
            if (username is null)
                throw new InvalidOperationException("The username or password is incorrect.");
            _signedIn(username);
        }
        catch (Exception exception)
        {
            _error.Text = EntityEditorWindow.FriendlyError(exception);
        }
    }
}

internal sealed class PromptWindow : Window
{
    private readonly TextBox? _input;
    private readonly TextBlock _error;
    private readonly Action<string?> _complete;

    public PromptWindow(string title, string message, bool requestText, Action<string?> complete)
    {
        _complete = complete;
        Title = title;
        Width = 440;
        MaxWidth = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.Sheet;

        var body = Ui.Vertical(14);
        body.Children.Add(Ui.SectionTitle(title));
        body.Children.Add(Ui.MutedText(message, 13));
        if (requestText)
        {
            _input = Ui.Input("Reason");
            _input.MaxLength = 200;
            body.Children.Add(Ui.Field("Reason", _input));
        }
        else
            _input = null;

        _error = Ui.Text(string.Empty, 13, Ui.Danger);
        body.Children.Add(_error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var cancel = Ui.Button("Cancel");
        cancel.Click += (_, _) => Close();
        var confirm = Ui.Button(requestText ? "Confirm" : "Delete", primary: !requestText, destructive: !requestText);
        confirm.Click += (_, _) => Confirm();
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);
        body.Children.Add(buttons);
        Content = new Border { Child = body, Padding = new Avalonia.Thickness(24), Background = Ui.Sheet };
    }

    private void Confirm()
    {
        if (_input is not null && string.IsNullOrWhiteSpace(_input.Text))
        {
            _error.Text = "Enter a reason to continue.";
            return;
        }
        _complete(_input?.Text);
        Close(true);
    }
}

internal sealed class PaymentWindow : Window
{
    private readonly TextBox _amount;
    private readonly TextBox _date;
    private readonly TextBox _method;
    private readonly TextBox _reference;
    private readonly TextBlock _error;
    private readonly Action<decimal, string, string, string?> _complete;

    public PaymentWindow(string title, string balance, string currency, Action<decimal, string, string, string?> complete)
    {
        _complete = complete;
        Title = title;
        Width = 450;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.Sheet;

        var body = Ui.Vertical(14);
        body.Children.Add(Ui.PageTitle(title));
        body.Children.Add(Ui.Banner($"Outstanding balance  {currency} {balance}"));
        _amount = Ui.Input("0.00");
        _amount.MaxLength = 18;
        body.Children.Add(Ui.Field("Payment amount", _amount, "Use the amount as displayed in your selected currency."));
        _date = Ui.Input("YYYY-MM-DD", Ui.CurrentDate);
        body.Children.Add(Ui.Field("Payment date", _date, "Use YYYY-MM-DD."));
        _method = Ui.Input("Cash, bank transfer, cheque");
        _method.MaxLength = 80;
        body.Children.Add(Ui.Field("Method", _method));
        _reference = Ui.Input("Receipt or transaction number (optional)");
        _reference.MaxLength = 100;
        body.Children.Add(Ui.Field("Reference (optional)", _reference));
        _error = Ui.Text(string.Empty, 13, Ui.Danger);
        body.Children.Add(_error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var cancel = Ui.Button("Cancel");
        cancel.Click += (_, _) => Close();
        var save = Ui.Button("Record payment", primary: true);
        save.Click += (_, _) => Save();
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        body.Children.Add(actions);
        Content = new Border { Child = body, Padding = new Avalonia.Thickness(24), Background = Ui.Sheet };
    }

    private void Save()
    {
        if (!decimal.TryParse(_amount.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var amount) &&
            !decimal.TryParse(_amount.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
        {
            _error.Text = "Enter a valid payment amount.";
            return;
        }
        try
        {
            _complete(amount, _date.Text ?? string.Empty, _method.Text ?? string.Empty, _reference.Text);
            Close(true);
        }
        catch (Exception exception)
        {
            _error.Text = EntityEditorWindow.FriendlyError(exception);
        }
    }
}

internal sealed class ExamEditorWindow : Window
{
    private readonly long _examId;
    private readonly TextBox _name;
    private readonly TextBox _date;
    private readonly TextBox _maximum;
    private readonly TextBlock _error;
    private readonly UniversityDatabase _database;

    public ExamEditorWindow(UniversityDatabase database, ExamEntry exam)
    {
        _database = database;
        _examId = exam.Id;
        Title = "Edit exam";
        Width = 430;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.Sheet;
        _name = Ui.Input("Exam name", exam.Name);
        _name.MaxLength = 100;
        _date = Ui.Input("YYYY-MM-DD", exam.ExamDate);
        _maximum = Ui.Input("100", exam.MaximumMark.ToString(CultureInfo.InvariantCulture));
        _error = Ui.Text(string.Empty, 13, Ui.Danger);
        var body = Ui.Vertical(14);
        body.Children.Add(Ui.PageTitle("Edit exam"));
        body.Children.Add(Ui.Field("Exam name", _name));
        body.Children.Add(Ui.Field("Exam date", _date, "Use YYYY-MM-DD."));
        body.Children.Add(Ui.Field("Maximum mark", _maximum));
        body.Children.Add(_error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var cancel = Ui.Button("Cancel");
        cancel.Click += (_, _) => Close();
        var save = Ui.Button("Save changes", primary: true);
        save.Click += (_, _) => Save();
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        body.Children.Add(actions);
        Content = new Border { Child = body, Padding = new Thickness(24), Background = Ui.Sheet };
    }

    private void Save()
    {
        if (!decimal.TryParse(_maximum.Text, NumberStyles.Number, CultureInfo.CurrentCulture, out var maximum) &&
            !decimal.TryParse(_maximum.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out maximum))
        {
            _error.Text = "Enter a valid maximum mark.";
            return;
        }
        try
        {
            _database.UpdateExam(_examId, _name.Text ?? string.Empty, _date.Text ?? string.Empty, maximum);
            Close(true);
        }
        catch (Exception exception)
        {
            _error.Text = EntityEditorWindow.FriendlyError(exception);
        }
    }
}

internal sealed class PasswordChangeWindow : Window
{
    private readonly TextBox _current;
    private readonly TextBox _next;
    private readonly TextBox _confirm;
    private readonly TextBlock _error;
    private readonly UniversityDatabase _database;

    public PasswordChangeWindow(UniversityDatabase database)
    {
        _database = database;
        Title = "Change password";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.Sheet;

        var body = Ui.Vertical(14);
        body.Children.Add(Ui.PageTitle("Change password"));
        _current = Ui.PasswordInput("Current password");
        _next = Ui.PasswordInput("At least 10 characters");
        _confirm = Ui.PasswordInput("Repeat new password");
        body.Children.Add(Ui.Field("Current password", _current));
        body.Children.Add(Ui.Field("New password", _next));
        body.Children.Add(Ui.Field("Confirm new password", _confirm));
        _error = Ui.Text(string.Empty, 13, Ui.Danger);
        body.Children.Add(_error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var cancel = Ui.Button("Cancel");
        cancel.Click += (_, _) => Close();
        var save = Ui.Button("Save password", primary: true);
        save.Click += (_, _) => Change();
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        body.Children.Add(actions);
        Content = new Border { Child = body, Padding = new Avalonia.Thickness(24), Background = Ui.Sheet };
    }

    private void Change()
    {
        var password = _next.Text ?? string.Empty;
        if (password != (_confirm.Text ?? string.Empty))
        {
            _error.Text = "The new passwords do not match.";
            return;
        }
        try
        {
            _database.ChangePassword(_current.Text ?? string.Empty, password);
            Close(true);
        }
        catch (Exception exception)
        {
            _error.Text = EntityEditorWindow.FriendlyError(exception);
        }
    }
}
