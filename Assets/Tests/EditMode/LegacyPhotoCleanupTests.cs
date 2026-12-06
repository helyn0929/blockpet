using System.Collections.Generic;
using BlockPet.Data;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>
    /// 刪除 SharedPhotos 舊欄位 imageBase64Jpg（2026-12-06 使用者同意）：PhotoBlobs 有同一張、內容一樣才刪，
    /// 沒有或不一樣就跳過；已經是新格式的不算。
    /// </summary>
    public class LegacyPhotoCleanupTests
    {
        [Test]
        public void Decide_DeleteOnlyWhenBlobIdentical()
        {
            Assert.AreEqual(LegacyPhotoCleanup.Verdict.Delete, LegacyPhotoCleanup.Decide("QUJD", "QUJD"));
            Assert.AreEqual(LegacyPhotoCleanup.Verdict.SkipNoBlob, LegacyPhotoCleanup.Decide("QUJD", null));
            Assert.AreEqual(LegacyPhotoCleanup.Verdict.SkipNoBlob, LegacyPhotoCleanup.Decide("QUJD", ""));
            Assert.AreEqual(LegacyPhotoCleanup.Verdict.SkipDifferent, LegacyPhotoCleanup.Decide("QUJD", "QUJE"));
            Assert.AreEqual(LegacyPhotoCleanup.Verdict.AlreadyNew, LegacyPhotoCleanup.Decide(null, "QUJD"));
            Assert.AreEqual(LegacyPhotoCleanup.Verdict.AlreadyNew, LegacyPhotoCleanup.Decide("", null));
        }

        [Test]
        public void Batches_SplitsByFifty()
        {
            var ids = new List<string>();
            for (int i = 0; i < 120; i++) ids.Add("p" + i);
            var b = LegacyPhotoCleanup.Batches(ids, LegacyPhotoCleanup.BatchSize);
            Assert.AreEqual(50, LegacyPhotoCleanup.BatchSize);
            Assert.AreEqual(3, b.Count);
            Assert.AreEqual(50, b[0].Count);
            Assert.AreEqual(20, b[2].Count);
            Assert.AreEqual("p50", b[1][0]);
            Assert.AreEqual(0, LegacyPhotoCleanup.Batches(new List<string>(), 50).Count);
        }

        [Test]
        public void FieldPath_PointsOnlyAtOldField()
        {
            Assert.AreEqual("Rooms/R1/SharedPhotos/p9/imageBase64Jpg", LegacyPhotoCleanup.FieldPath("R1", "p9"));
        }
    }
}
