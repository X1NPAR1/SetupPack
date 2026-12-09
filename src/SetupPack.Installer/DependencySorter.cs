using SetupPack.Core.Models;

namespace SetupPack.Installer;

public static class DependencySorter
{
    /// <summary>
    /// Adds missing dependencies from the catalog and orders items so dependencies come first
    /// (Kahn's algorithm, stable by input order). Throws on cycles.
    /// </summary>
    public static List<AppItem> Sort(IEnumerable<AppItem> selected, AppCatalog catalog)
    {
        var all = new Dictionary<string, AppItem>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        var stack = new Stack<AppItem>(selected.Reverse());
        while (stack.Count > 0)
        {
            var item = stack.Pop();
            if (!all.TryAdd(item.Id, item))
            {
                continue;
            }

            order.Add(item.Id);
            foreach (var dep in item.DependsOn)
            {
                var d = catalog.Find(dep) ?? throw new InvalidOperationException($"{item.Id} depends on unknown item {dep}");
                stack.Push(d);
            }
        }

        var indegree = all.Keys.ToDictionary(k => k, k => all[k].DependsOn.Count, StringComparer.OrdinalIgnoreCase);
        var result = new List<AppItem>();
        var ready = new List<string>(order.Where(id => indegree[id] == 0));
        while (ready.Count > 0)
        {
            var id = ready[0];
            ready.RemoveAt(0);
            result.Add(all[id]);
            foreach (var dependent in order.Where(o => all[o].DependsOn.Contains(id, StringComparer.OrdinalIgnoreCase)))
            {
                if (--indegree[dependent] == 0)
                {
                    ready.Add(dependent);
                }
            }

            ready.Sort((a, b) => order.IndexOf(a).CompareTo(order.IndexOf(b)));
        }

        if (result.Count != all.Count)
        {
            throw new InvalidOperationException("Dependency cycle: " + string.Join(", ", all.Keys.Except(result.Select(r => r.Id))));
        }

        return result;
    }
}
