using System.Text.Json;
using System.Threading;

namespace NetCenter;

internal sealed record Profile(string Name, string Username)
{
    public string Display => $"{Name}   ·   {Username}";
}

internal sealed record AccountReply(bool Ok, string? Message, int? Code, Profile[]? Accounts, string? Default)
{
    // A portal can include addresses or account details in its free-form response.
    public string AuthenticationStatus => Code switch
    {
        0 => "当前连接已放行",
        1 => "未能确认放行，请检查账号或稍后手动重试",
        2 => "当前网络无需认证或门户暂不可用",
        3 => "请检查所选账号的配置",
        4 => "其他认证正在进行",
        _ => "校园网服务暂不可用，请检查账号和运行环境"
    };
}

internal sealed class AccountClient(RuntimePaths paths, CancellationToken stop)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public Task<AccountReply> List() => Send(new { action = "list" });
    public Task<AccountReply> Save(string name, string username, string password) =>
        Send(new { action = "save", includeProfiles = true, name, username, password });
    public Task<AccountReply> Delete(string name) => Send(new { action = "delete", includeProfiles = true, name });
    public Task<AccountReply> Select(string name) => Send(new { action = "select_default", includeProfiles = true, name });
    public Task<AccountReply> Clear() => Send(new { action = "clear_default", includeProfiles = true });
    public Task<AccountReply> Authenticate(string name) => Send(new { action = "auth", name }, true);
    public Task<AccountReply> Automatic() => Send(new { action = "auto" }, true);

    private async Task<AccountReply> Send(object command, bool allowFailure = false)
    {
        var output = await BackendProcessRunner.RunAsync(paths.Python(), paths.Backend,
            JsonSerializer.Serialize(command), stop);
        var reply = JsonSerializer.Deserialize<AccountReply>(output, Json)
            ?? throw new InvalidOperationException("校园网服务未返回结果");
        if (!reply.Ok && !allowFailure) throw new InvalidOperationException(reply.Message ?? "操作失败");
        return reply;
    }
}
