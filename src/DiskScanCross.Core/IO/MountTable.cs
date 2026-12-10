using System.Text;

namespace DiskScanCross.Core.IO
{
    /// <summary>One line of <c>/proc/self/mountinfo</c>: where a file system is attached and what kind it is.</summary>
    public sealed record MountEntry(string MountPoint, string FileSystemType)
    {
        private static readonly HashSet<string> PseudoTypes = new(StringComparer.Ordinal)
        {
            "proc", "sysfs", "devtmpfs", "devpts", "cgroup", "cgroup2", "debugfs", "tracefs", "securityfs",
            "pstore", "bpf", "configfs", "fusectl", "mqueue", "hugetlbfs", "autofs", "binfmt_misc",
            "efivarfs", "selinuxfs", "rpc_pipefs", "nsfs"
        };

        /// <summary>
        /// Kernel interfaces, not storage. Scanning them is meaningless (and some contain files that
        /// claim to be terabytes long), so they are skipped even when other mounts are followed.
        /// </summary>
        public bool IsPseudo => PseudoTypes.Contains(FileSystemType);
    }

    /// <summary>The mounts of the machine. Only Linux exposes them in a file; elsewhere the table is empty.</summary>
    public static class MountTable
    {
        private const string MountInfoPath = "/proc/self/mountinfo";

        public static IReadOnlyList<MountEntry> Load()
        {
            if (!OperatingSystem.IsLinux())
            {
                return Array.Empty<MountEntry>();
            }

            try
            {
                return Parse(File.ReadLines(MountInfoPath));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Array.Empty<MountEntry>();
            }
        }

        /// <summary>
        /// Parses <c>mountinfo</c> lines:
        /// <c>36 35 98:0 /root /mnt rw,noatime master:1 - ext3 /dev/root rw</c>.
        /// Fields 0-5 are fixed, then come optional fields up to a lone <c>-</c>, then the file system type.
        /// Malformed lines are ignored.
        /// </summary>
        public static IReadOnlyList<MountEntry> Parse(IEnumerable<string> lines)
        {
            var result = new List<MountEntry>();

            foreach (var line in lines)
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 10)
                {
                    continue;
                }

                int separator = Array.IndexOf(parts, "-", 6);
                if (separator < 0 || separator + 1 >= parts.Length)
                {
                    continue;
                }

                result.Add(new MountEntry(Unescape(parts[4]), parts[separator + 1]));
            }

            return result;
        }

        // The kernel writes space, tab, newline and backslash as a backslash and three octal digits.
        internal static string Unescape(string value)
        {
            if (!value.Contains('\\'))
            {
                return value;
            }

            var builder = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] == '\\' && i + 3 < value.Length && IsOctal(value[i + 1]) && IsOctal(value[i + 2]) && IsOctal(value[i + 3]))
                {
                    builder.Append((char)Convert.ToInt32(value.Substring(i + 1, 3), 8));
                    i += 3;
                }
                else
                {
                    builder.Append(value[i]);
                }
            }

            return builder.ToString();
        }

        private static bool IsOctal(char c) => c >= '0' && c <= '7';
    }
}
