// Copyright 2026 Google LLC
//
// Licensed under the Apache License, Version 2.0 (the "License"); you may not
// use this file except in compliance with the License. You may obtain a copy of
// the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS, WITHOUT
// WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the
// License for the specific language governing permissions and limitations under
// the License.

using System.Text;
using Bookshelf.Services;
using Xunit;

namespace Bookshelf.Tests;

public sealed class ImageUploaderTests
{
    public static IEnumerable<object[]> SupportedImageSamples()
    {
        yield return [TestImages.Jpeg, "image/jpeg", "jpg"];
        yield return [TestImages.Png, "image/png", "png"];
        yield return [TestImages.Gif87a, "image/gif", "gif"];
        yield return [TestImages.Gif89a, "image/gif", "gif"];
        yield return [TestImages.WebP, "image/webp", "webp"];
    }

    [Theory]
    [MemberData(nameof(SupportedImageSamples))]
    public async Task UploadAsync_DetectsTypeFromMagicBytesAndGeneratesUniqueNames(
        byte[] bytes,
        string expectedMimeType,
        string expectedExtension)
    {
        FakeObjectStorage storage = new();
        ImageUploader uploader = new("example-project_bucket", storage);

        using MemoryStream first = new(bytes);
        using MemoryStream second = new(bytes);
        string name1 = await uploader.UploadAsync(first);
        string name2 = await uploader.UploadAsync(second);

        Assert.NotEqual(name1, name2);
        Assert.Matches($@"^[0-9a-f]{{32}}\.{expectedExtension}$", name1);
        Assert.Equal(expectedMimeType, storage.Objects[name1].ContentType);
        Assert.Equal("example-project_bucket", storage.UploadBucketNames[0]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><script>alert(1)</script></html>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>")]
    [InlineData("RIFF1234WAVE")]
    public async Task UploadAsync_RejectsNonImageContents(string payload)
    {
        FakeObjectStorage storage = new();
        ImageUploader uploader = new("example-project_bucket", storage);

        using MemoryStream stream = new(Encoding.UTF8.GetBytes(payload));
        await Assert.ThrowsAsync<InvalidUploadException>(() => uploader.UploadAsync(stream));
        Assert.Empty(storage.Objects);
    }

    [Fact]
    public async Task UploadAsync_EnforcesTwoMebibyteLimit()
    {
        FakeObjectStorage storage = new();
        ImageUploader uploader = new("example-project_bucket", storage);

        byte[] atLimit = new byte[ImageUploader.MaxBytes];
        Array.Copy(TestImages.Png, atLimit, TestImages.Png.Length);
        using (MemoryStream ok = new(atLimit))
        {
            string stored = await uploader.UploadAsync(ok);
            Assert.True(storage.Objects.ContainsKey(stored));
        }

        byte[] overLimit = new byte[ImageUploader.MaxBytes + 1];
        Array.Copy(TestImages.Png, overLimit, TestImages.Png.Length);
        using MemoryStream tooLarge = new(overLimit);
        await Assert.ThrowsAsync<InvalidUploadException>(() => uploader.UploadAsync(tooLarge));
    }

    [Theory]
    [InlineData("other.png")]
    [InlineData("../00000000000000000000000000000000.png")]
    [InlineData("00000000000000000000000000000000.svg")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA.png")]
    [InlineData("")]
    public async Task ReadAndDelete_IgnoreNonCoverObjectNames(string objectName)
    {
        FakeObjectStorage storage = new();
        storage.Objects[objectName] = (TestImages.Png, "image/png");
        ImageUploader uploader = new("example-project_bucket", storage);

        Assert.Null(uploader.GetContentType(objectName));
        Assert.Null(await uploader.ReadAsync(objectName));
        await uploader.DeleteAsync(objectName);

        Assert.Empty(storage.DownloadCalls);
        Assert.Empty(storage.DeleteCalls);
        Assert.True(storage.Objects.ContainsKey(objectName));
    }

    [Fact]
    public async Task ReadAndDelete_HandleMissingCoverGracefully()
    {
        FakeObjectStorage storage = new();
        ImageUploader uploader = new("example-project_bucket", storage);
        string missingCover = "0123456789abcdef0123456789abcdef.png";

        Assert.Null(await uploader.ReadAsync(missingCover));
        await uploader.DeleteAsync(missingCover);
    }
}
