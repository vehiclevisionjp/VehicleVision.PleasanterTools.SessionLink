namespace VehicleVision.PleasanterTools.SessionLink;

public sealed record PleasanterDepartment(int DeptId, string DeptCode, string DeptName);

public sealed record PleasanterGroup(int GroupId, string GroupName);

/// <summary>確認済みの本人の所属。グループは直接・組織経由・入れ子を Pleasanter が展開済みで、無効なものを含まない。</summary>
public sealed record PleasanterMembership(IReadOnlyList<PleasanterDepartment> Departments, IReadOnlyList<PleasanterGroup> Groups);

public enum MembershipCheck
{
    Found,
    // 未ログイン（Cookie なし・期限切れ）。
    NotLoggedIn,
    // API が使えない（テナントの無効化・利用者の禁止・IP 制限）。
    ApiUnavailable,
    // 想定外の応答や通信の失敗、または確認済みの本人・テナントと一致しない。
    Failed
}

/// <summary>所属のうち、何を取るか（規則が使う分だけ取れば、Pleasanter の API の呼び出しを減らせる）。</summary>
[Flags]
public enum MembershipScope
{
    None = 0,
    // 部署の ID だけ（本人確認の応答に含まれるので、追加の呼び出しは要らない）。名前・コードは空。
    DepartmentId = 1,
    // 部署の名前・コードも（api/depts/get を呼ぶ）。
    DepartmentName = 2 | DepartmentId,
    // 所属グループ（api/groups/get を呼ぶ）。
    Groups = 4,
    All = DepartmentName | Groups
}

public sealed record MembershipResult(MembershipCheck Status, PleasanterMembership? Membership = null);

/// <summary>確認済みの本人の所属を取る経路。既定は Cookie の API（<see cref="PleasanterSsoClient.GetMembershipAsync"/>）。DB 経路はこの形で別に実装できる。</summary>
public interface IPleasanterMembershipSource
{
    /// <param name="tenantId">アプリの信頼済み設定のテナント ID。</param>
    /// <param name="confirmedUserId">本人確認（<see cref="SessionResult"/>）で確認済みの利用者 ID。他人の ID を渡さない。</param>
    /// <param name="forwardingCookie"><see cref="PleasanterSsoClient.GetForwardingCookie"/> の戻り値。DB 経路は使わない。</param>
    /// <param name="trustedClientIp">信頼済みプロキシで確定した IP。</param>
    Task<MembershipResult> ReadAsync(int tenantId, int confirmedUserId, string? forwardingCookie,
        System.Net.IPAddress? trustedClientIp, CancellationToken cancellationToken);
}
