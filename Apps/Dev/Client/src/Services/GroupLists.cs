namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// The changes made to groups while they are edited. A group left empty is dropped.
/// </summary>
internal static class GroupLists
{
    extension<TItem>(List<List<TItem>> groups)
    {
        /// <summary>Moves an item one place, which at the end of a group takes it into the group beside it.</summary>
        /// <param name="group">Its group.</param>
        /// <param name="index">Its place in the group.</param>
        /// <param name="step">-1 to move it up, 1 to move it down.</param>
        public void Move(int group, int index, int step)
        {
            TItem item = groups[group][index];
            int place = index + step;
            if (place >= 0 && place < groups[group].Count)
            {
                groups[group].RemoveAt(index);
                groups[group].Insert(place, item);
                return;
            }

            int other = group + step;
            if (other < 0 || other >= groups.Count)
            {
                return;
            }

            groups[group].RemoveAt(index);
            groups[other].Insert(step < 0 ? groups[other].Count : 0, item);
            groups.RemoveAll(held => held.Count == 0);
        }

        /// <summary>Removes an item.</summary>
        /// <param name="group">Its group.</param>
        /// <param name="index">Its place in the group.</param>
        public void Drop(int group, int index)
        {
            groups[group].RemoveAt(index);
            groups.RemoveAll(held => held.Count == 0);
        }
    }

    extension(IReadOnlyList<IReadOnlyList<AgentPick>> groups)
    {
        /// <summary>Gets drafts of saved picks to edit.</summary>
        /// <returns>The drafts.</returns>
        public List<List<TargetDraft>> Drafts()
            => [.. groups.Where(group => group.Count > 0).Select(group => group.Select(pick => new TargetDraft { AgentId = pick.AgentId, LevelId = pick.LevelId }).ToList())];
    }

    extension(List<List<TargetDraft>> groups)
    {
        /// <summary>Gets the agents and levels named, without groups left empty.</summary>
        /// <returns>The picks.</returns>
        public IReadOnlyList<IReadOnlyList<AgentPick>> Picks()
            => [.. groups
                .Select(group => (IReadOnlyList<AgentPick>)[.. group.Where(item => item.AgentId.Length > 0 && item.LevelId.Length > 0).Select(item => new AgentPick { AgentId = item.AgentId, LevelId = item.LevelId })])
                .Where(group => group.Count > 0)];
    }
}
