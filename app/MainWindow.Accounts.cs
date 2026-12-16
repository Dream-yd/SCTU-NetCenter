using System.Windows;
using System.Windows.Controls;

namespace NetCenter;

public partial class MainWindow
{
    private readonly AutomaticSignIn automatic = new(TimeProvider.System);
    private readonly AccountClient accounts;
    private string? defaultAccount;
    private readonly System.Threading.SemaphoreSlim accountQueue = new(1, 1);
    private int pendingChanges;
    private bool Editing => pendingChanges > 0;
    private bool authenticating;
    private int listVersion;

    private async Task LoadAccounts()
    {
        var version = ++listVersion;
        var result = await accounts.List();
        if (version != listVersion || exiting) return;
        ApplyProfiles(result);
    }

    private void ApplyProfiles(AccountReply result, string? select = null)
    {
        var profiles = result.Accounts ?? [];
        Accounts.ItemsSource = profiles;
        if (select != null && profiles.FirstOrDefault(profile => profile.Name == select) is Profile match)
        {
            Accounts.SelectedItem = match;
            Accounts.ScrollIntoView(match);
        }
        defaultAccount = result.Default;
        StopAutomatic.IsEnabled = defaultAccount != null;
        DefaultAccount.Text = "自动认证账号：" + (defaultAccount ?? "未设置");
    }

    private async Task ChangeAccount(Func<Task<AccountReply>> operation, string success,
        bool affectsDefault, bool clearFields = false, string? savedName = null)
    {
        pendingChanges++;
        ProfileCommands.IsEnabled = Editor.IsEnabled = Accounts.IsEnabled = false;
        var selection = savedName ?? (Accounts.SelectedItem as Profile)?.Name;
        await accountQueue.WaitAsync();
        ++listVersion;
        StatusText.Text = "正在更新账号…";
        try
        {
            var result = await operation();
            if (affectsDefault || defaultAccount != result.Default)
            {
                defaultAccount = null;
                automatic.Reset();
            }
            Password.Clear();
            if (clearFields) { AccountName.Clear(); UserId.Clear(); }
            ApplyProfiles(result, clearFields ? null : selection);
            ShowFeedback(success);
        }
        catch (Exception ex) { StatusText.Text = "账号操作失败：" + ex.Message; }
        finally
        {
            pendingChanges--;
            if (!Editing) ProfileCommands.IsEnabled = Editor.IsEnabled = Accounts.IsEnabled = true;
            accountQueue.Release();
        }
    }

    private async void SaveClick(object sender, RoutedEventArgs e)
    {
        var name = AccountName.Text.Trim();
        var username = UserId.Text.Trim();
        if (name.Length == 0) { AccountName.Focus(); StatusText.Text = "请填写账号名称"; return; }
        if (username.Length == 0) { UserId.Focus(); StatusText.Text = "请填写校园网账号"; return; }
        var password = Password.Password;
        if (password.Length == 0) { Password.Focus(); StatusText.Text = "请填写校园网密码"; return; }
        await ChangeAccount(() => accounts.Save(name, username, password), "账号已保存", name == defaultAccount,
            savedName: name);
    }

    private void NewAccount(object sender, RoutedEventArgs e)
    {
        Accounts.SelectedItem = null;
        AccountName.Clear();
        UserId.Clear();
        Password.Clear();
        AccountName.Focus();
        StatusText.Text = "输入新的账号名称，保存后可选择是否自动认证";
    }

    private void AccountSelected(object sender, SelectionChangedEventArgs e)
    {
        var profile = Accounts.SelectedItem as Profile;
        AuthenticateAccount.IsEnabled = profile != null && !authenticating;
        SetDefaultAccount.IsEnabled = RemoveAccount.IsEnabled = profile != null;
        if (profile == null) return;
        AccountName.Text = profile.Name;
        UserId.Text = profile.Username;
        Password.Clear();
    }

    private Profile? Selected()
    {
        if (Accounts.SelectedItem is Profile profile) return profile;
        StatusText.Text = "请先选择账号";
        return null;
    }

    private async void DefaultClick(object sender, RoutedEventArgs e)
    {
        if (Selected() is Profile profile)
            await ChangeAccount(() => accounts.Select(profile.Name), "自动认证账号已保存", true);
    }

    private async void ClearDefaultClick(object sender, RoutedEventArgs e) =>
        await ChangeAccount(accounts.Clear, "已停止使用默认账号自动认证", true);

    private async void DeleteClick(object sender, RoutedEventArgs e)
    {
        if (Selected() is not Profile profile || !Confirm("删除账号", $"删除账号“{profile.Name}”？")) return;
        await ChangeAccount(() => accounts.Delete(profile.Name), "账号已删除", profile.Name == defaultAccount, true);
    }

    private async void AuthenticateClick(object sender, RoutedEventArgs e)
    {
        if (Selected() is not Profile profile || authenticating || Editing) return;
        var version = listVersion;
        var link = latest?.Link.Sig;
        void Report(string message)
        {
            if (exiting) return;
            if (version == listVersion && link == latest?.Link.Sig && Accounts.SelectedItem is Profile selected &&
                selected.Name == profile.Name) StatusText.Text = message;
            else if (StatusText.Text == "正在检查并认证…") StatusText.Text = "网络或账号已变化，请重新检查状态";
        }
        authenticating = true;
        var button = (System.Windows.Controls.Button)sender;
        button.IsEnabled = false;
        StatusText.Text = "正在检查并认证…";
        try
        {
            var result = await accounts.Authenticate(profile.Name);
            Report(result.AuthenticationStatus);
        }
        catch (Exception ex) { Report("认证未完成：" + ex.Message); }
        finally { button.IsEnabled = Accounts.SelectedItem is Profile; authenticating = false; }
    }
}
