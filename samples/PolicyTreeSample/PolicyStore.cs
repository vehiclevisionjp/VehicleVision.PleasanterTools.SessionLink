using System.Text.Json;
using System.Text.Json.Serialization;
using VehicleVision.PleasanterTools.SessionLink;

namespace PolicyTreeSample;

/// <summary>ツリーの 1 ノード（組織・グループ・ユーザー）。<see cref="Id"/> は Pleasanter の ID。<see cref="Name"/> は表示用で、判定には使わない。</summary>
public sealed class PolicyNode
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public LoginPolicyEffect Effect { get; set; }
}

/// <summary>保存する規則の全体。<see cref="ToRules"/> で SessionLink の <see cref="LoginPolicyRules"/> に変える。</summary>
public sealed class PolicyDocument
{
    public LoginPolicyEffect Tenant { get; set; }
    public bool RequireTenantManager { get; set; }
    public bool TenantManagerOrLoginPolicy { get; set; }
    public List<PolicyNode> Departments { get; set; } = [];
    public List<PolicyNode> Groups { get; set; } = [];
    public List<PolicyNode> Users { get; set; } = [];

    public LoginPolicyRules ToRules() => new()
    {
        Tenant = Tenant,
        RequireTenantManager = RequireTenantManager,
        TenantManagerOrLoginPolicy = TenantManagerOrLoginPolicy,
        Departments = ToTable(Departments),
        Groups = ToTable(Groups),
        Users = ToTable(Users)
    };

    private static Dictionary<int, LoginPolicyEffect> ToTable(IEnumerable<PolicyNode> nodes) =>
        nodes.GroupBy(n => n.Id).ToDictionary(g => g.Key, g => g.Last().Effect);
}

/// <summary>規則を JSON ファイルに保存する。サンプルのため、排他は 1 つのプロセス内の lock だけ。</summary>
public sealed class PolicyStore(IConfiguration configuration, IHostEnvironment environment)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object gate = new();
    private readonly string path = Path.GetFullPath(configuration["PolicyFile"] ?? "App_Data/policy.json", environment.ContentRootPath);

    public PolicyDocument Load()
    {
        lock (gate)
        {
            if (!File.Exists(path))
            {
                return new PolicyDocument();
            }
            try
            {
                return JsonSerializer.Deserialize<PolicyDocument>(File.ReadAllText(path), Options) ?? new PolicyDocument();
            }
            catch (JsonException)
            {
                // 壊れたファイルは、規則なし（= 全員拒否）として扱う。
                return new PolicyDocument();
            }
        }
    }

    public void Save(PolicyDocument document)
    {
        lock (gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(document, Options));
        }
    }
}
