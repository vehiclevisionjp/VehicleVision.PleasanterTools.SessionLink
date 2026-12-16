using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace VehicleVision.PleasanterTools.SessionLink;

// 利用者の Cookie で api/users/get（Own）・api/depts/get（Own）・api/groups/get（GroupMembers）を呼び、本人の所属を取る。
// グループの問い合わせに渡す UserId は、Own の応答で得た値だけ。確認済みの ID と一致しなければ失敗にする。
internal sealed class PleasanterApiMembershipSource(HttpClient client, Uri baseUrl, TimeSpan timeout) : IPleasanterMembershipSource
{
    private const string UsersBody = """{"ApiVersion":1.1,"View":{"ColumnFilterHash":{"UserId":"[\"Own\"]"}}}""";
    private const string DeptsBody = """{"ApiVersion":1.1,"View":{"ColumnFilterHash":{"DeptId":"[\"Own\"]"}}}""";
    private const int MaxResponseBytes = 1048576;

    internal sealed class Reply(MembershipCheck status, JsonElement[]? rows = null, JsonDocument? document = null) : IDisposable
    {
        public MembershipCheck Status { get; } = status;
        public JsonElement[]? Rows { get; } = rows;
        public void Dispose() => document?.Dispose();
    }

    public Task<MembershipResult> ReadAsync(int tenantId, int confirmedUserId, string? forwardingCookie,
        IPAddress? trustedClientIp, CancellationToken cancellationToken) =>
        ReadAsync(tenantId, confirmedUserId, forwardingCookie, trustedClientIp, MembershipScope.All, null, cancellationToken);

    // verified を渡すと、本人確認の応答を再利用して api/users/get を省く（同じ Cookie で確認した結果であること）。
    public async Task<MembershipResult> ReadAsync(int tenantId, int confirmedUserId, string? forwardingCookie,
        IPAddress? trustedClientIp, MembershipScope scope, SessionResult? verified, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tenantId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(confirmedUserId);
        if (string.IsNullOrEmpty(forwardingCookie))
        {
            return new(MembershipCheck.NotLoggedIn);
        }
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            return await ReadCoreAsync(tenantId, confirmedUserId, forwardingCookie, trustedClientIp, scope, verified, limit.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(MembershipCheck.Failed);
        }
    }

    private async Task<MembershipResult> ReadCoreAsync(int tenantId, int confirmedUserId, string cookie,
        IPAddress? ip, MembershipScope scope, SessionResult? verified, CancellationToken cancellationToken)
    {
        long deptId;
        if (verified is { Status: SessionCheck.Verified, DeptId: { } reusedDept })
        {
            // 本人確認の応答を再利用する。確認済みの本人・テナントと一致しなければ失敗にする（呼び出しを省いても検査は省かない）。
            if (verified.UserId != confirmedUserId || verified.TenantId is { } verifiedTenant && verifiedTenant != tenantId)
            {
                return new(MembershipCheck.Failed);
            }
            deptId = reusedDept;
        }
        else
        {
            using var users = await PostAsync("api/users/get", UsersBody, cookie, ip, cancellationToken);
            if (users.Status != MembershipCheck.Found)
            {
                return new(users.Status);
            }
            if (users.Rows is not { Length: 1 } userRows || !Number(userRows[0], "UserId", out var userId) || userId != confirmedUserId
                || userRows[0].TryGetProperty("TenantId", out _) && (!Number(userRows[0], "TenantId", out var tenant) || tenant != tenantId))
            {
                return new(MembershipCheck.Failed);
            }
            deptId = 0;
            if (userRows[0].TryGetProperty("DeptId", out _) && (!Number(userRows[0], "DeptId", out deptId) || deptId is < 0 or > int.MaxValue))
            {
                return new(MembershipCheck.Failed);
            }
        }

        // 部署とグループは互いに依存しないので同時に呼ぶ（要るものだけ）。
        var deptTask = scope.HasFlag(MembershipScope.DepartmentName) && deptId > 0
            ? PostAsync("api/depts/get", DeptsBody, cookie, ip, cancellationToken)
            : null;
        // 他人の ID は渡さない。確認済みで Own の応答と一致した UserId だけを使う。
        var groupsBody = """{"ApiVersion":1.1,"View":{"ColumnFilterHash":{"GroupMembers":"[""" + confirmedUserId.ToString(System.Globalization.CultureInfo.InvariantCulture) + """]"}}}""";
        var groupTask = scope.HasFlag(MembershipScope.Groups)
            ? PostAsync("api/groups/get", groupsBody, cookie, ip, cancellationToken)
            : null;
        try
        {
            return await CombineAsync(deptId, scope, deptTask, groupTask);
        }
        finally
        {
            await DisposeQuietlyAsync(deptTask);
            await DisposeQuietlyAsync(groupTask);
        }
    }

    private static async Task DisposeQuietlyAsync(Task<Reply>? task)
    {
        if (task is null)
        {
            return;
        }
        try
        {
            (await task).Dispose();
        }
        catch (Exception)
        {
            // 取り消し・通信失敗は、呼び出し側の結果の組み立てで扱い済み。
        }
    }

    private static async Task<MembershipResult> CombineAsync(long deptId, MembershipScope scope, Task<Reply>? deptTask, Task<Reply>? groupTask)
    {
        var departments = new List<PleasanterDepartment>();
        if (deptTask is not null)
        {
            var depts = await deptTask;
            if (depts.Status != MembershipCheck.Found)
            {
                return new(depts.Status);
            }
            if (depts.Rows is not { Length: 1 } deptRows || !Number(deptRows[0], "DeptId", out var ownDept) || ownDept != deptId)
            {
                return new(MembershipCheck.Failed);
            }
            departments.Add(new((int)deptId, Text(deptRows[0], "DeptCode"), Text(deptRows[0], "DeptName")));
        }
        else if (deptId > 0 && scope.HasFlag(MembershipScope.DepartmentId))
        {
            departments.Add(new((int)deptId, "", ""));
        }

        var list = new List<PleasanterGroup>();
        if (groupTask is not null)
        {
            var groups = await groupTask;
            if (groups.Status != MembershipCheck.Found)
            {
                return new(groups.Status);
            }
            foreach (var row in groups.Rows!)
            {
                if (!Number(row, "GroupId", out var groupId) || groupId is <= 0 or > int.MaxValue)
                {
                    return new(MembershipCheck.Failed);
                }
                if (list.All(g => g.GroupId != groupId))
                {
                    list.Add(new((int)groupId, Text(row, "GroupName")));
                }
            }
        }
        return new(MembershipCheck.Found, new PleasanterMembership(departments, list));
    }

    private async Task<Reply> PostAsync(string path, string body, string cookie, IPAddress? ip, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUrl, path))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("Cookie", cookie);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (ip is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", ip.ToString());
        }
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            switch ((int)response.StatusCode)
            {
                case 401:
                    return new(MembershipCheck.NotLoggedIn);
                case 403:
                    return new(MembershipCheck.ApiUnavailable);
                case 200:
                    return Parse(await ReadLimitedAsync(response.Content, cancellationToken));
                default:
                    return new(MembershipCheck.Failed);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or JsonException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            return new(MembershipCheck.Failed);
        }
    }

    // StatusCode が 200 で、Data を全件読めている（TotalCount と一致）ときだけ行を返す。足りなければ安全側で失敗。
    internal static Reply Parse(byte[]? body)
    {
        if (body is null)
        {
            return new(MembershipCheck.Failed);
        }
        JsonDocument? document = null;
        try
        {
            document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !Number(root, "StatusCode", out var status) || status != 200
                || !root.TryGetProperty("Response", out var response) || response.ValueKind != JsonValueKind.Object
                || !Number(response, "TotalCount", out var total)
                || !response.TryGetProperty("Data", out var data) || data.ValueKind != JsonValueKind.Array
                || data.GetArrayLength() != total || data.EnumerateArray().Any(row => row.ValueKind != JsonValueKind.Object))
            {
                document.Dispose();
                return new(MembershipCheck.Failed);
            }
            return new(MembershipCheck.Found, data.EnumerateArray().ToArray(), document);
        }
        catch (JsonException)
        {
            document?.Dispose();
            return new(MembershipCheck.Failed);
        }
    }

    private static async Task<byte[]?> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                return null;
            }
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static string Text(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private static bool Number(JsonElement element, string name, out long value)
    {
        value = 0;
        if (!element.TryGetProperty(name, out var property))
        {
            return false;
        }
        return property.ValueKind switch
        {
            JsonValueKind.Number => property.TryGetInt64(out value),
            JsonValueKind.String => long.TryParse(property.GetString(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out value),
            _ => false
        };
    }
}
