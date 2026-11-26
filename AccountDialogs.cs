using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;

namespace UniversityManagementSystem;

internal sealed class AccountClaimWindow : Window
{
    public AccountClaimWindow(UniversityDatabase database)
    {
        Title = "Claim account or reset password";
        Width = 500;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var code = Ui.Input("Code from the administrator");
        code.MaxLength = 64;
        var username = Ui.Input("Username");
        username.MaxLength = 64;
        var password = Ui.PasswordInput("At least 10 characters");
        var confirm = Ui.PasswordInput("Repeat password");
        var error = Ui.Feedback(Ui.Danger);
        var cancel = Ui.Button("Cancel");
        cancel.Click += (_, _) => Close(null);
        var save = Ui.Button("Set password", primary: true);
        save.Click += (_, _) =>
        {
            try
            {
                var nextPassword = password.Text ?? string.Empty;
                if (nextPassword != (confirm.Text ?? string.Empty))
                    throw new InvalidOperationException("The passwords do not match.");
                var name = username.Text ?? string.Empty;
                database.RedeemAccountCode(code.Text ?? string.Empty, name, nextPassword);
                Close(name.Trim());
            }
            catch (Exception exception)
            {
                error.Text = EntityEditorWindow.FriendlyError(exception);
            }
        };

        var body = Ui.Vertical(14);
        body.Children.Add(Ui.PageTitle(Title));
        body.Children.Add(Ui.Field("Account code", code));
        body.Children.Add(Ui.Field("Username", username, "Use your existing username when resetting a password."));
        body.Children.Add(Ui.Field("Password", password));
        body.Children.Add(Ui.Field("Confirm password", confirm));
        body.Children.Add(error);
        body.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
            Children = { cancel, save }
        });
        Ui.SetDialogContent(this, body);
    }
}

internal sealed class AccountCodeWindow : Window
{
    public AccountCodeWindow(string name, bool reset, IssuedAccountCode issued)
    {
        Title = reset ? "Password reset code" : "Account claim code";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var body = Ui.Vertical(14);
        body.Children.Add(Ui.PageTitle(Title));
        body.Children.Add(Ui.Text($"Share this code with {name}. It is shown once and can be used once."));
        var code = Ui.Input("Account code", issued.Value);
        code.IsReadOnly = true;
        body.Children.Add(Ui.Field("Account code", code, $"Expires {issued.ExpiresAt.ToLocalTime():g}."));
        var feedback = Ui.Feedback(Ui.SuccessInk);
        body.Children.Add(feedback);
        var copy = Ui.Button("Copy code");
        copy.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard)
            {
                try
                {
                    await clipboard.SetTextAsync(issued.Value);
                    feedback.Foreground = Ui.SuccessInk;
                    feedback.Text = "Code copied.";
                }
                catch (Exception)
                {
                    feedback.Foreground = Ui.Danger;
                    feedback.Text = "Select the code and copy it from the text field.";
                }
            }
        };
        var done = Ui.Button("Done", primary: true);
        done.Click += (_, _) => Close();
        body.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
            Children = { copy, done }
        });
        Ui.SetDialogContent(this, body);
    }
}
