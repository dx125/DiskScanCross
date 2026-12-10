using DiskScanCross.Core.IO;

namespace DiskScanCross.Core.DiskEntities
{
    /// <summary>One page of a directory listing: the largest entries plus a summary of the rest.</summary>
    public sealed record TreeSlice(IReadOnlyList<BaseFileSystemEntity> Entries, int OtherCount, long OtherSize);

    /// <summary>Read-only queries over scanned trees. Nothing here changes the entities.</summary>
    public static class EntityTree
    {
        /// <summary>
        /// The entities from the scan root down to <paramref name="path"/>, inclusive; empty when the path
        /// is not inside any of the roots or does not exist in the scanned tree.
        /// </summary>
        public static IReadOnlyList<BaseFileSystemEntity> FindChain(IEnumerable<BaseFileSystemEntity> roots, string path)
        {
            string target;
            try
            {
                target = PathRules.WithTrailingSeparator(path);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return Array.Empty<BaseFileSystemEntity>();
            }

            foreach (var root in roots)
            {
                if (!IsPrefix(root, target))
                {
                    continue;
                }

                var chain = new List<BaseFileSystemEntity> { root };
                var current = root;

                while (!IsSame(current, target))
                {
                    if (current is not DirectoryEntityInfo directory)
                    {
                        return Array.Empty<BaseFileSystemEntity>();
                    }

                    var next = directory.Children.FirstOrDefault(child => IsPrefix(child, target));
                    if (next == null)
                    {
                        return Array.Empty<BaseFileSystemEntity>();
                    }

                    chain.Add(next);
                    current = next;
                }

                return chain;
            }

            return Array.Empty<BaseFileSystemEntity>();
        }

        /// <summary>The entry itself, or null when it is not in the scanned tree.</summary>
        public static BaseFileSystemEntity? Find(IEnumerable<BaseFileSystemEntity> roots, string path) =>
            FindChain(roots, path).LastOrDefault();

        /// <summary>The <paramref name="limit"/> largest entries (ties by name); the rest are only counted and summed.</summary>
        public static TreeSlice Slice(IEnumerable<BaseFileSystemEntity> children, int limit)
        {
            var ordered = children
                .OrderByDescending(child => child.Size)
                .ThenBy(child => child.Name, StringComparer.Ordinal)
                .ToList();

            int take = Math.Clamp(limit, 0, ordered.Count);
            var entries = ordered.Take(take).ToList();
            long otherSize = ordered.Skip(take).Sum(child => child.Size);

            return new TreeSlice(entries, ordered.Count - take, otherSize);
        }

        /// <summary>The <paramref name="limit"/> largest files of all the trees, biggest first.</summary>
        public static IReadOnlyList<FileEntityInfo> LargestFiles(IEnumerable<BaseFileSystemEntity> roots, int limit)
        {
            if (limit <= 0)
            {
                return Array.Empty<FileEntityInfo>();
            }

            // A min-heap of the best `limit` files so far: memory stays bounded however large the tree is.
            var heap = new PriorityQueue<FileEntityInfo, long>();
            var pending = new Stack<BaseFileSystemEntity>(roots);

            while (pending.Count > 0)
            {
                switch (pending.Pop())
                {
                    case DirectoryEntityInfo directory:
                        foreach (var child in directory.Children)
                        {
                            pending.Push(child);
                        }
                        break;

                    case FileEntityInfo file:
                        if (heap.Count < limit)
                        {
                            heap.Enqueue(file, file.Size);
                        }
                        else if (heap.TryPeek(out _, out var smallest) && file.Size > smallest)
                        {
                            heap.Dequeue();
                            heap.Enqueue(file, file.Size);
                        }
                        break;
                }
            }

            var result = new List<FileEntityInfo>(heap.Count);
            while (heap.TryDequeue(out var file, out _))
            {
                result.Add(file);
            }

            result.Reverse();
            return result;
        }

        // `target` ends with a separator, so "/data/a" is not taken for a prefix of "/data/ab/".
        private static bool IsPrefix(BaseFileSystemEntity entity, string target) =>
            target.StartsWith(PathRules.WithTrailingSeparator(entity.FullPath), PathRules.Comparison);

        private static bool IsSame(BaseFileSystemEntity entity, string target) =>
            string.Equals(PathRules.WithTrailingSeparator(entity.FullPath), target, PathRules.Comparison);
    }
}
