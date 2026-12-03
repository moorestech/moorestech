using System.Collections.Generic;
using System.Linq;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    internal static class RecipeDependencyGroups
    {
        internal static IReadOnlyList<int[]> Order(bool[][] influences)
        {
            // 相互到達するレシピを一群にし、入力元から順に並べる
            // Group mutually reachable recipes and order the groups from upstream to downstream.
            var reachability = Enumerable.Range(0, influences.Length).Select(ReachableFrom).ToArray();
            var remaining = Enumerable.Range(0, influences.Length).ToList();
            var components = new List<int[]>();
            while (remaining.Count > 0)
            {
                var root = remaining[0];
                var component = remaining.Where(other => reachability[root].Contains(other) && reachability[other].Contains(root)).ToArray();
                components.Add(component);
                foreach (var member in component) remaining.Remove(member);
            }

            // 到達可能な下流群の数は、依存リンクを辿るたびに必ず減る
            // The count of reachable downstream recipes strictly decreases across component edges.
            return components.OrderByDescending(component => reachability[component[0]].Count).ToList();

            #region Internal

            HashSet<int> ReachableFrom(int origin)
            {
                var found = new HashSet<int> { origin };
                var pending = new Queue<int>();
                pending.Enqueue(origin);
                while (pending.Count > 0)
                {
                    var next = pending.Dequeue();
                    for (var target = 0; target < influences.Length; target++)
                    {
                        if (influences[next][target] && found.Add(target)) pending.Enqueue(target);
                    }
                }
                return found;
            }

            #endregion
        }
    }
}
