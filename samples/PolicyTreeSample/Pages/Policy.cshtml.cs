using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using VehicleVision.PleasanterTools.SessionLink;

namespace PolicyTreeSample.Pages;

/// <summary>画面の 1 ノード分の値。</summary>
public sealed record NodeView(string Prefix, string Name, string? IdText, LoginPolicyEffect Effect, string Icon, string? RemoveOp);

public sealed class PolicyModel(PolicyStore store, IConfiguration configuration) : PageModel
{
    private const int MaxNodesPerLevel = 200;
    private const int MaxNameLength = 50;

    public PolicyDocument Document { get; private set; } = new();
    public int TenantId => configuration.GetValue("Pleasanter:TenantId", 1);
    public string? Message { get; private set; }
    public string? Error { get; private set; }

    public void OnGet()
    {
        Document = store.Load();
        Message = TempData["Message"] as string;
        Error = TempData["Error"] as string;
    }

    /// <summary>1 つのフォームで、保存・追加・削除をまとめて受ける。どの操作でも、画面の指定を先に反映する。</summary>
    public IActionResult OnPost()
    {
        var document = store.Load();
        ApplyEffects(document);
        var op = Request.Form["op"].ToString();

        string? error = null;
        string message = "保存しました";
        if (op.StartsWith("add-", StringComparison.Ordinal))
        {
            error = Add(document, op["add-".Length..]);
            message = "追加して、保存しました";
        }
        else if (op.StartsWith("remove-", StringComparison.Ordinal))
        {
            Remove(document, op["remove-".Length..]);
            message = "削除して、保存しました";
        }
        store.Save(document);
        if (error is null)
        {
            TempData["Message"] = message;
        }
        else
        {
            TempData["Error"] = error;
        }
        return RedirectToPage();
    }

    private static List<PolicyNode>? Level(PolicyDocument document, string key) => key switch
    {
        "dept" => document.Departments,
        "group" => document.Groups,
        "user" => document.Users,
        _ => null
    };

    private void ApplyEffects(PolicyDocument document)
    {
        document.Tenant = Parse(Request.Form["effect-tenant"], document.Tenant);
        var mode = Request.Form["tenant-manager-mode"].ToString();
        document.RequireTenantManager = mode == "and";
        document.TenantManagerOrLoginPolicy = mode == "or";
        foreach (var key in new[] { "dept", "group", "user" })
        {
            foreach (var node in Level(document, key)!)
            {
                node.Effect = Parse(Request.Form[$"effect-{key}-{node.Id}"], node.Effect);
            }
        }
    }

    private static LoginPolicyEffect Parse(string? value, LoginPolicyEffect fallback) =>
        Enum.TryParse<LoginPolicyEffect>(value, out var effect) && Enum.IsDefined(effect) ? effect : fallback;

    private string? Add(PolicyDocument document, string key)
    {
        var level = Level(document, key);
        if (level is null)
        {
            return "追加先の階層が不正です";
        }
        var name = Request.Form[$"new-{key}-name"].ToString().Trim();
        if (!int.TryParse(Request.Form[$"new-{key}-id"], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var id) || id <= 0)
        {
            return "ID は 1 以上の整数で入力してください";
        }
        if (name.Length is 0 or > MaxNameLength)
        {
            return $"名前は 1〜{MaxNameLength} 文字で入力してください";
        }
        if (level.Find(n => n.Id == id) is { } existing)
        {
            existing.Name = name;
            return null;
        }
        if (level.Count >= MaxNodesPerLevel)
        {
            return $"1 つの階層に追加できるのは {MaxNodesPerLevel} 件までです";
        }
        level.Add(new PolicyNode { Id = id, Name = name });
        level.Sort((a, b) => a.Id.CompareTo(b.Id));
        return null;
    }

    private static void Remove(PolicyDocument document, string target)
    {
        var parts = target.Split('-', 2);
        if (parts.Length == 2 && int.TryParse(parts[1], out var id) && Level(document, parts[0]) is { } level)
        {
            level.RemoveAll(n => n.Id == id);
        }
    }
}
