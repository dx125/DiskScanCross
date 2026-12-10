using DiskScanCross.Core.AnalyzeService;
using DiskScanCross.Core.IO;

namespace DiskScanCross.Core.Tests
{
    public class MountTableTests
    {
        private static readonly string[] Sample =
        {
            "22 28 0:21 / /sys rw,nosuid,nodev,noexec,relatime shared:7 - sysfs sysfs rw",
            "23 28 0:22 / /proc rw,nosuid,nodev,noexec,relatime shared:13 - proc proc rw",
            "28 1 8:2 / / rw,relatime shared:1 - ext4 /dev/sda2 rw,errors=remount-ro",
            "40 28 8:3 / /home rw,relatime shared:25 - ext4 /dev/sda3 rw",
            "55 28 8:5 / /mnt/my\\040disk rw,relatime - ntfs3 /dev/sda5 rw",
            "garbage line"
        };

        [Fact]
        public void Parse_ReadsMountPointsAndTypes()
        {
            var mounts = MountTable.Parse(Sample);

            Assert.Equal(5, mounts.Count);
            Assert.Contains(new MountEntry("/home", "ext4"), mounts);
            Assert.Contains(new MountEntry("/proc", "proc"), mounts);
        }

        [Fact]
        public void Parse_DecodesOctalEscapesInMountPoints()
        {
            var mounts = MountTable.Parse(Sample);

            Assert.Contains(mounts, m => m.MountPoint == "/mnt/my disk" && m.FileSystemType == "ntfs3");
        }

        [Fact]
        public void Parse_SkipsMalformedLines()
        {
            Assert.Empty(MountTable.Parse(new[] { "", "1 2 3", "a b c d e f g h i j" }));
        }

        [Fact]
        public void IsPseudo_TrueForKernelInterfacesOnly()
        {
            var mounts = MountTable.Parse(Sample).ToDictionary(m => m.MountPoint);

            Assert.True(mounts["/proc"].IsPseudo);
            Assert.True(mounts["/sys"].IsPseudo);
            Assert.False(mounts["/"].IsPseudo);
            Assert.False(mounts["/home"].IsPseudo);
        }

        [Fact]
        public void BuildSkippedDirectories_StayOnFileSystemSkipsEveryMount()
        {
            var options = new ScanOptions { StayOnFileSystem = true };

            var skipped = options.BuildSkippedDirectories(MountTable.Parse(Sample));

            Assert.Contains(PathRules.Normalize("/home"), skipped);
            Assert.Contains(PathRules.Normalize("/proc"), skipped);
        }

        [Fact]
        public void BuildSkippedDirectories_FollowingMountsStillSkipsKernelInterfaces()
        {
            var options = new ScanOptions { StayOnFileSystem = false };

            var skipped = options.BuildSkippedDirectories(MountTable.Parse(Sample));

            Assert.DoesNotContain(PathRules.Normalize("/home"), skipped);
            Assert.Contains(PathRules.Normalize("/proc"), skipped);
            Assert.Contains(PathRules.Normalize("/sys"), skipped);
        }
    }
}
