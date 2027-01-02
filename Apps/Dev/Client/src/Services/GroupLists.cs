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

    extension(IReadOnlyList<IReadOnlyList<string>> groups)
    {
        /// <summary>Gets drafts of saved groups of agents to edit.</summary>
        /// <returns>The drafts.</returns>
        public List<List<TargetDraft>> Drafts()
            => [.. groups.Where(group => group.Count > 0).Select(group => group.Select(id => new TargetDraft { AgentId = id }).ToList())];
    }

    extension(List<List<TargetDraft>> groups)
    {
        /// <summary>Gets the agents named, without groups left empty.</summary>
        /// <returns>The groups of agents.</returns>
        public IReadOnlyList<IReadOnlyList<string>> AgentIds()
            => [.. groups.Select(group => (IReadOnlyList<string>)[.. group.Select(item => item.AgentId).Where(id => id.Length > 0)]).Where(group => group.Count > 0)];
    }
}
