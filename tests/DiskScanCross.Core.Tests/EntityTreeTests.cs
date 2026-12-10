using DiskScanCross.Core.DiskEntities;

namespace DiskScanCross.Core.Tests
{
    public class EntityTreeTests
    {
        // /scan  (root)
        //   big.bin 500
        //   data/            (sub)
        //     a.bin 30
        //     deeper/
        //       b.bin 4
        //   data2/
        //     c.bin 1
        private readonly DirectoryEntityInfo _root;

        public EntityTreeTests()
        {
            _root = new DirectoryEntityInfo("scan", PathOf(), DateTime.Now);
            var data = new DirectoryEntityInfo("data", PathOf("data"), DateTime.Now);
            var deeper = new DirectoryEntityInfo("deeper", PathOf("data", "deeper"), DateTime.Now);
            var data2 = new DirectoryEntityInfo("data2", PathOf("data2"), DateTime.Now);

            _root.Children.Add(new FileEntityInfo("big.bin", PathOf("big.bin"), 500, ".bin", DateTime.Now));
            _root.Children.Add(data);
            _root.Children.Add(data2);
            data.Children.Add(new FileEntityInfo("a.bin", PathOf("data", "a.bin"), 30, ".bin", DateTime.Now));
            data.Children.Add(deeper);
            deeper.Children.Add(new FileEntityInfo("b.bin", PathOf("data", "deeper", "b.bin"), 4, ".bin", DateTime.Now));
            data2.Children.Add(new FileEntityInfo("c.bin", PathOf("data2", "c.bin"), 1, ".bin", DateTime.Now));
            _root.CalculateSize();
        }

        private string PathOf(params string[] parts) =>
            Path.GetFullPath(Path.Combine(new[] { Path.GetTempPath(), "scan" }.Concat(parts).ToArray()));

        [Fact]
        public void Find_ReturnsTheRootForItsOwnPath()
        {
            Assert.Same(_root, EntityTree.Find(new[] { _root }, _root.FullPath));
        }

        [Fact]
        public void Find_ReturnsNestedEntries()
        {
            var entity = EntityTree.Find(new[] { _root }, PathOf("data", "deeper", "b.bin"));

            Assert.Equal("b.bin", entity?.Name);
        }

        [Fact]
        public void FindChain_ListsEveryLevelFromTheRoot()
        {
            var chain = EntityTree.FindChain(new[] { _root }, PathOf("data", "deeper"));

            Assert.Equal(new[] { "scan", "data", "deeper" }, chain.Select(e => e.Name));
        }

        [Fact]
        public void Find_DoesNotMistakeASiblingWithTheSamePrefix()
        {
            Assert.Null(EntityTree.Find(new[] { _root }, PathOf("dat")));
            Assert.Equal("data2", EntityTree.Find(new[] { _root }, PathOf("data2"))?.Name);
        }

        [Fact]
        public void Find_ReturnsNullOutsideTheScannedTree()
        {
            Assert.Null(EntityTree.Find(new[] { _root }, PathOf("missing", "x.bin")));
            Assert.Null(EntityTree.Find(new[] { _root }, Path.Combine(Path.GetTempPath(), "other")));
        }

        [Fact]
        public void Find_ResolvesDotDotSegmentsBeforeLooking()
        {
            var entity = EntityTree.Find(new[] { _root }, PathOf("data", "deeper", "..", "a.bin"));

            Assert.Equal("a.bin", entity?.Name);
        }

        [Fact]
        public void Slice_KeepsTheLargestAndSumsTheRest()
        {
            var slice = EntityTree.Slice(_root.Children, 1);

            Assert.Equal("big.bin", Assert.Single(slice.Entries).Name);
            Assert.Equal(2, slice.OtherCount);
            Assert.Equal(35, slice.OtherSize); // data (34) + data2 (1)
        }

        [Fact]
        public void Slice_WithLimitAboveCountReturnsEverything()
        {
            var slice = EntityTree.Slice(_root.Children, 100);

            Assert.Equal(3, slice.Entries.Count);
            Assert.Equal(0, slice.OtherCount);
            Assert.Equal(0, slice.OtherSize);
        }

        [Fact]
        public void LargestFiles_ReturnsBiggestFirstAcrossTheWholeTree()
        {
            var files = EntityTree.LargestFiles(new[] { _root }, 2);

            Assert.Equal(new[] { "big.bin", "a.bin" }, files.Select(f => f.Name));
        }

        [Fact]
        public void LargestFiles_ZeroLimitIsEmpty()
        {
            Assert.Empty(EntityTree.LargestFiles(new[] { _root }, 0));
        }
    }
}
