using Sgt.Modules.Assistant.Application.Ports;
using Sgt.Modules.Assistant.Domain;

namespace Sgt.Modules.Assistant.Application;

/// <summary>Araç kayıt defteri: yalnız beyaz listedeki adlar kaydedilir; liste dışı araç kaydı başlangıçta hata verir (Spec 048 KK3).</summary>
public sealed class ToolRegistry
{
    private readonly Dictionary<string, IAssistantTool> _tools;

    public ToolRegistry(IEnumerable<IAssistantTool> tools)
    {
        ArgumentNullException.ThrowIfNull(tools);
        _tools = [];
        foreach (var tool in tools)
        {
            if (!AssistantTools.IsAllowed(tool.Name))
            {
                throw new InvalidOperationException($"'{tool.Name}' asistan araçları beyaz listesinde yok.");
            }

            _tools[tool.Name] = tool;
        }
    }

    public IAssistantTool? Find(string? name) => name is not null && AssistantTools.IsAllowed(name) && _tools.TryGetValue(name, out var t) ? t : null;
}

/// <summary>İşlem yürütücüleri kayıt defteri: para hareketi veya beyaz liste dışı tür kaydı başlangıçta hata verir (Spec 049 KK2).</summary>
public sealed class ActionRegistry
{
    private readonly Dictionary<string, IActionExecutor> _executors;

    public ActionRegistry(IEnumerable<IActionExecutor> executors)
    {
        ArgumentNullException.ThrowIfNull(executors);
        _executors = [];
        foreach (var executor in executors)
        {
            if (ActionKinds.Check(executor.Kind) is { } error)
            {
                throw new InvalidOperationException($"'{executor.Kind}' asistan işlemi olarak kaydedilemez: {error.Code}");
            }

            _executors[executor.Kind] = executor;
        }
    }

    public IActionExecutor? Find(string? kind) => kind is not null && _executors.TryGetValue(kind, out var e) ? e : null;
}
