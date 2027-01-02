namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Which Git LFS files the kept states of a product name. What each commit names that its parent did not is worked out
/// once and remembered beside the product's repository, so a file is known to be unused without reading it again.
/// </summary>
internal interface ILfsStates
{
    /// <summary>
    /// Takes in the commits that are new, forgets those no reference reaches any more, and removes the files left that no
    /// kept one names. One written lately stays, as work under way may be about to name it.
    /// </summary>
    /// <param name="space">The suite, whose lock is held.</param>
    /// <param name="productId">The product.</param>
    /// <param name="unnamed">How long a file stays that none names.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>A task.</returns>
    Task Sweep(SuiteSpace space, string productId, TimeSpan unnamed, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class LfsStates : ILfsStates
{
    // The record is a line for each commit, followed by one for each file it names anew. All goes through files, since a
    // failure in a pipe goes unseen and a list cut short would have what is still used removed.
    private readonly string sweep = """
        set -e
        export LC_ALL=C GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1
        notes=$1/dev
        mkdir -p "$notes"
        states=$notes/states
        [ -f "$states" ] || : > "$states"
        work=$(mktemp -d)
        trap 'rm -rf "$work"' EXIT
        : > "$work/found"
        git --git-dir="$1" rev-list --all --parents > "$work/reached"
        awk 'FILENAME == ARGV[1] { if ($1 == "commit") known[$2]; next } !($1 in known) { print (NF > 1) ? $1 " " $2 : $1 }' "$states" "$work/reached" > "$work/new"
        if [ -s "$work/new" ]; then
          git --git-dir="$1" diff-tree --stdin -r --root --no-renames --diff-filter=d --raw --no-abbrev < "$work/new" > "$work/changed"
          awk '/^:/ { if ($2 ~ /^100/) print $4, commit; next } { commit = $1 }' "$work/changed" > "$work/blobs"
          git --git-dir="$1" cat-file --batch-check='%(objectname) %(objectsize) %(rest)' < "$work/blobs" > "$work/sizes"
          awk '$2 ~ /^[0-9]+$/ && $2 > 120 && $2 < 1024 { print $1, $3 }' "$work/sizes" > "$work/small"
          git --git-dir="$1" cat-file --batch='commit %(rest)' < "$work/small" > "$work/content"
          sed -n -e '/^commit [0-9a-f]\{40,64\}$/p' -e 's/^oid sha256:\([0-9a-f]\{64\}\)$/\1/p' "$work/content" > "$work/named"
          awk '/^commit / { if ($0 == last) next; last = $0 } { print }' "$work/named" >> "$work/found"
          awk '{ print "commit " $1 }' "$work/new" >> "$work/found"
        fi
        awk 'FILENAME == ARGV[1] { reached[$1]; next } /^commit / { on = ($2 in reached) } on { print }' "$work/reached" "$states" > "$work/kept"
        gone=
        cmp -s "$states" "$work/kept" || gone=1
        if [ -n "$gone" ] || [ -s "$work/found" ]; then
          cat "$work/found" >> "$work/kept"
          cp "$work/kept" "$states.partial"
          mv "$states.partial" "$states"
        fi
        cd "$1/lfs/objects" 2>/dev/null || exit 0
        [ -n "$gone" ] || [ "$2" -lt 20160 ] || [ -z "$(find "$notes/swept" -mtime -7 2>/dev/null)" ] || exit 0
        find . -type f -mmin "+$2" -printf '%f %P\n' > "$work/listed"
        sort "$work/listed" > "$work/old"
        awk '!/^commit /' "$states" > "$work/ids"
        sort -u "$work/ids" > "$work/used"
        join -v 1 "$work/old" "$work/used" > "$work/unused"
        cut -d' ' -f2- "$work/unused" > "$work/paths"
        xargs -r -d '\n' rm -f -- < "$work/paths"
        touch "$notes/swept"
        """;

    /// <inheritdoc />
    public Task Sweep(SuiteSpace space, string productId, TimeSpan unnamed, CancellationToken cancellation = default)
        => space.Machine.Shell(sweep, [space.Repository(productId), $"{(long)unnamed.TotalMinutes}"], cancellation);
}
