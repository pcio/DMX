using Pcio.Lighting.Core.Domain;

namespace Pcio.Lighting.Engine.Services;

public static class ShowGraphAnalysis
{
    public static bool HasUncoveredVisits(IEnumerable<ShowTransition> edges)
    {
        long nextVisit = 1;
        foreach (var edge in edges.OrderBy(edge => edge.MinimumVisit ?? 1))
        {
            if ((edge.MinimumVisit ?? 1) > nextVisit) return true;
            if (!edge.MaximumVisit.HasValue) return false;
            nextVisit = (long)edge.MaximumVisit.Value + 1;
        }
        return true;
    }

    public static IReadOnlySet<Guid> InstantCycleTransitions(LightingShow show)
    {
        var instant = show.Transitions.Where(edge => edge.Trigger == ShowTrigger.Timer && edge.HoldSeconds == 0 && edge.DurationSeconds == 0).ToArray();
        var outgoing = show.States.ToDictionary(state => state.Id, _ => new List<Guid>());
        var incoming = show.States.ToDictionary(state => state.Id, _ => new List<Guid>());
        foreach (var edge in instant) { outgoing[edge.SourceStateId].Add(edge.DestinationStateId); incoming[edge.DestinationStateId].Add(edge.SourceStateId); }
        var visited = new HashSet<Guid>(); var order = new List<Guid>();
        foreach (var start in outgoing.Keys)
        {
            if (!visited.Add(start)) continue;
            var pending = new Stack<(Guid State, int Next)>(); pending.Push((start, 0));
            while (pending.TryPop(out var item))
            {
                if (item.Next == outgoing[item.State].Count) { order.Add(item.State); continue; }
                pending.Push((item.State, item.Next + 1));
                var target = outgoing[item.State][item.Next];
                if (visited.Add(target)) pending.Push((target, 0));
            }
        }
        var component = new Dictionary<Guid, int>();
        var sizes = new List<int>();
        for (var index = order.Count - 1; index >= 0; index--)
        {
            var start = order[index];
            if (component.ContainsKey(start)) continue;
            var number = sizes.Count; var count = 0;
            var pending = new Stack<Guid>(); pending.Push(start); component.Add(start, number);
            while (pending.TryPop(out var state))
            {
                count++;
                foreach (var target in incoming[state]) if (component.TryAdd(target, number)) pending.Push(target);
            }
            sizes.Add(count);
        }
        return instant.Where(edge => component[edge.SourceStateId] == component[edge.DestinationStateId] &&
            (edge.SourceStateId == edge.DestinationStateId || sizes[component[edge.SourceStateId]] > 1)).Select(edge => edge.Id).ToHashSet();
    }
}
