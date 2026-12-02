using System.Data.Common;

namespace VehicleVision.PleasanterTools.SessionLink;

public enum PleasanterDbms
{
    SqlServer,
    PostgreSql,
    MySql
}

public enum ApiKeyStatus
{
    Unavailable,
    Missing,
    InsufficientStrength,
    Ready
}

public sealed record PleasanterApiKeyPolicy
{
    public int MinimumLength { get; init; }
    public bool RequirePleasanterFormat { get; init; }

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegative(MinimumLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MinimumLength, 128);
    }
}

public interface IPleasanterApiKeyStatusStore
{
    /// <summary>本人と API キーの状態を照合する。</summary>
    Task<ApiKeyStatus> ReadAsync(int tenantId, int userId, string loginId, PleasanterApiKeyPolicy policy,
        CancellationToken cancellationToken);
}

/// <summary>読み取り専用接続を使い、キーの値を取得せず本人とキーの発行状態を照合する。</summary>
public sealed class PleasanterApiKeyStatusStore(
    PleasanterDbms dbms, Func<DbConnection> createReadOnlyConnection) : IPleasanterApiKeyStatusStore
{
    private readonly string query = BuildQuery(dbms);

    public async Task<ApiKeyStatus> ReadAsync(int tenantId, int userId, string loginId, PleasanterApiKeyPolicy policy,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tenantId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(loginId);
        ArgumentNullException.ThrowIfNull(policy);
        policy.Validate();

        await using var connection = createReadOnlyConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = query;
        AddParameter(command, "@tenant", tenantId);
        AddParameter(command, "@user", userId);
        AddParameter(command, "@minimum", policy.MinimumLength);
        AddParameter(command, "@standard", policy.RequirePleasanterFormat ? 1 : 0);
        await using var row = await command.ExecuteReaderAsync(cancellationToken);
        if (!await row.ReadAsync(cancellationToken) || row.IsDBNull(0)
            || !string.Equals(loginId, row.GetString(0), StringComparison.OrdinalIgnoreCase)
            || row.IsDBNull(1) || row.IsDBNull(2) || Convert.ToBoolean(row.GetValue(1)) || Convert.ToBoolean(row.GetValue(2)))
        {
            return ApiKeyStatus.Unavailable;
        }
        var status = (ApiKeyStatus)Convert.ToInt32(row.GetValue(3));
        return await row.ReadAsync(cancellationToken) ? ApiKeyStatus.Unavailable : status;
    }

    internal static string BuildQuery(PleasanterDbms dbms)
    {
        (char Open, char Close) quote = dbms switch
        {
            PleasanterDbms.SqlServer => ('[', ']'),
            PleasanterDbms.PostgreSql => ('"', '"'),
            PleasanterDbms.MySql => ('`', '`'),
            _ => throw new ArgumentOutOfRangeException(nameof(dbms))
        };
        string Q(string identifier) => $"{quote.Open}{identifier}{quote.Close}";
        var key = Q("ApiKey");
        var trimmed = $"LTRIM(RTRIM({key}))";
        var length = dbms == PleasanterDbms.SqlServer ? $"LEN({trimmed})" : $"CHAR_LENGTH({trimmed})";
        var standardLength = dbms == PleasanterDbms.SqlServer ? $"LEN({key} + 'x') - 1" : $"CHAR_LENGTH({key})";
        var hex = dbms switch
        {
            PleasanterDbms.SqlServer => $"{key} COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9A-Fa-f]%'",
            PleasanterDbms.PostgreSql => $"{key} ~ '^[0-9A-Fa-f]{{128}}$'",
            _ => $"REGEXP_LIKE({key}, '^[0-9A-Fa-f]{{128}}$', 'c')"
        };
        return $"SELECT {Q("LoginId")}, {Q("Disabled")}, {Q("Lockout")}, "
            + $"CASE WHEN {key} IS NULL OR {trimmed} = '' THEN {(int)ApiKeyStatus.Missing} "
            + $"WHEN {length} < @minimum OR (@standard = 1 AND NOT ({standardLength} = 128 AND {hex})) "
            + $"THEN {(int)ApiKeyStatus.InsufficientStrength} ELSE {(int)ApiKeyStatus.Ready} END FROM {Q("Users")} "
            + $"WHERE {Q("TenantId")} = @tenant AND {Q("UserId")} = @user";
    }

    private static void AddParameter(DbCommand command, string name, int value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
