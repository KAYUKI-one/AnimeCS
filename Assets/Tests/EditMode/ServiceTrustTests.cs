using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AnimeCS.Accounts;
using AnimeCS.Networking;
using NUnit.Framework;

namespace AnimeCS.Tests
{
    public sealed class ServiceTrustTests
    {
        private sealed class ReleaseHandler : HttpMessageHandler
        {
            public byte[] Manifest, Blob;
            public int BlobRequests;
            public Func<int,Task> BlobStarted;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
            {
                bool listing=request.RequestUri.AbsolutePath.EndsWith("/manifest",StringComparison.Ordinal);
                if (!listing)
                {
                    int number = Interlocked.Increment(ref BlobRequests);
                    if (BlobStarted != null) await BlobStarted(number).ConfigureAwait(false);
                }
                byte[] body=listing?Manifest:Blob;
                var response=new HttpResponseMessage(body==null?HttpStatusCode.NoContent:HttpStatusCode.OK);
                if (body!=null) response.Content=new ByteArrayContent(body);
                return response;
            }

            public void Release(string version,string text,params string[] paths)
            {
                Blob=Encoding.UTF8.GetBytes(text);
                string hash=Fingerprint(Blob);
                if (paths.Length == 0) paths = new[] { "art/card.txt" };
                var entries = paths.Select(path => $"{{\"path\":\"{path}\",\"sha256\":\"{hash}\",\"size\":{Blob.Length}}}");
                Manifest=Encoding.UTF8.GetBytes($"{{\"schema\":1,\"version\":\"{version}\",\"files\":[{string.Join(",",entries)}]}}");
            }
        }

        private sealed class ProgressLog : IProgress<string>
        {
            internal readonly List<string> Messages = new List<string>();
            public void Report(string value) { lock (Messages) Messages.Add(value); }
        }

        private string root;
        [SetUp] public void SetUp() => root=Path.Combine(Path.GetTempPath(),"AnimeCS-update-test-"+Guid.NewGuid().ToString("N"));
        [TearDown] public void TearDown() { if(Directory.Exists(root)) Directory.Delete(root,true); }
        private static string Fingerprint(byte[] bytes)
        {
            using var sha=SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }

        private static async Task MustFail<T>(Func<Task> check) where T:Exception
        {
            try { await check(); } catch (T) { return; }
            Assert.Fail("Expected "+typeof(T).Name);
        }

        [TestCase("https://assets.example.test",false,true)] [TestCase("http://assets.example.test",false,false)]
        [TestCase("http://assets.example.test",true,false)] [TestCase("http://192.0.2.4",true,false)]
        [TestCase("http://47.100.251.93:27841",false,false)]
        [TestCase("http://localhost",false,true)] [TestCase("http://127.0.0.1",false,true)]
        [TestCase("http://[::1]",false,true)] [TestCase("http://[::ffff:127.0.0.1]",false,true)]
        [TestCase("http://10.12.0.1",false,false)] [TestCase("http://10.12.0.1",true,true)]
        [TestCase("http://172.16.10.2",true,true)] [TestCase("http://172.32.1.1",true,false)]
        [TestCase("http://192.168.1.20",true,true)] [TestCase("http://[fd00::2]",true,true)]
        [TestCase("http://[::ffff:192.0.2.4]",true,false)] [TestCase("https://name@assets.example.test",false,false)]
        public void EndpointsRequireAnAuthenticatedRemoteOrExplicitPrivateNetwork(string uri,bool allowLan,bool accepted)
        {
            if (accepted) Assert.That(ServiceEndpoint.Resolve(uri,27842,allowLan),Is.Not.Empty);
            else Assert.Throws<ArgumentException>(()=>ServiceEndpoint.Resolve(uri,27842,allowLan));
        }

        [Test] public async Task AccountUpdateAndSettlementRequestsUseDirectOrigins()
        {
            using var handler=ServiceEndpoint.Handler();
            Assert.That(handler.AllowAutoRedirect,Is.False);
            try { Assert.That(handler.MaxConnectionsPerServer, Is.EqualTo(12)); }
            catch (NotImplementedException)
            {
                var origin = new Uri("http://127.0.0.1:27841");
                using var invoker = new HttpMessageInvoker(handler, false);
                using var request = new HttpRequestMessage(HttpMethod.Get, origin);
                await MustFail<OperationCanceledException>(() => invoker.SendAsync(request, new CancellationToken(true)));
                Assert.That(ServicePointManager.FindServicePoint(origin, null).ConnectionLimit, Is.EqualTo(12));
            }
            Assert.That(ServiceEndpoint.Resolve(null,27841,false),Is.EqualTo("http://127.0.0.1:27841"));
            const string direct="http://47.100.251.93:27841";
            Assert.That(ServiceEndpoint.Resolve(direct,27841,false,true),Is.EqualTo(direct));
            Assert.Throws<ArgumentException>(()=>ServiceEndpoint.Resolve("http://assets.example.test:27841",27841,false,true));
            Assert.That(UpdateCache.SourceDirectory(root,"https://one.example.test"),
                Is.Not.EqualTo(UpdateCache.SourceDirectory(root,"https://two.example.test")));
        }

        [Test] public async Task PrivateManifestNeedsAnIndependentPinBeforeFetchingBlobs()
        {
            const string url="http://192.168.1.20:27842";
            var release=new ReleaseHandler();
            using var client=new HttpClient(release);
            string empty=await UpdateCache.Check(client,url,root,CancellationToken.None,null,true);
            Assert.That(empty,Does.Contain("内置"));
            release.Release("v1","one");
            await MustFail<InvalidDataException>(()=>UpdateCache.Check(client,url,root,CancellationToken.None,null,true));
            Assert.That(release.BlobRequests,Is.Zero);
            string pin=Fingerprint(release.Manifest);
            await UpdateCache.Check(client,url,root,CancellationToken.None,pin,true);
            string installed=UpdateCache.Active(root,pin);
            Assert.That(File.ReadAllText(Path.Combine(installed,"art","card.txt")),Is.EqualTo("one"));
            release.Release("v2","two");
            await MustFail<InvalidDataException>(()=>UpdateCache.Check(client,url,root,CancellationToken.None,pin,true));
            Assert.That(release.BlobRequests,Is.EqualTo(1));
            Assert.That(UpdateCache.Active(root,pin),Is.EqualTo(installed));
            Assert.That(UpdateCache.Active(root,Fingerprint(release.Manifest)),Is.Null);
        }

        [Test] public async Task HttpsReleaseChecksEachBlobAndPreservesLastVerifiedDirectory()
        {
            const string url="https://assets.example.test";
            var release=new ReleaseHandler();
            using var client=new HttpClient(release);
            release.Release("v1","one");
            await UpdateCache.Check(client,url,root,CancellationToken.None);
            string installed=UpdateCache.Active(root);
            release.Release("v2","two");
            release.Blob=Encoding.UTF8.GetBytes("bad");
            await MustFail<InvalidDataException>(()=>UpdateCache.Check(client,url,root,CancellationToken.None));
            Assert.That(UpdateCache.Active(root),Is.EqualTo(installed));
            Assert.That(Directory.GetFiles(root,"*.part",SearchOption.AllDirectories),Is.Empty);
            release.Manifest=null;
            Assert.That(await UpdateCache.Check(client,url,root,CancellationToken.None),Does.Contain("已验证"));
        }

        [Test] public async Task MatchingManifestSkipsInstalledFilesAndBlobRequests()
        {
            const string url = "https://assets.example.test";
            var release = new ReleaseHandler();
            release.Release("cached", "verified", "a.txt", "b.txt");
            using var client = new HttpClient(release);
            string pin = Fingerprint(release.Manifest);
            await UpdateCache.Check(client, url, root, CancellationToken.None, pin);
            string installed = UpdateCache.Active(root, pin);
            Assert.That(release.BlobRequests, Is.EqualTo(2));

            using var locked = File.Open(Path.Combine(installed, "a.txt"), FileMode.Open, FileAccess.Read, FileShare.None);
            File.Delete(Path.Combine(installed, "b.txt"));
            var progress = new ProgressLog();
            string result = await UpdateCache.Check(client, url, root, CancellationToken.None, pin, progress: progress);
            Assert.That(result, Is.EqualTo("资源版本 cached 已就绪"));
            Assert.That(release.BlobRequests, Is.EqualTo(2));
            Assert.That(progress.Messages, Is.Empty);
            Assert.That(File.Exists(Path.Combine(installed, "b.txt")), Is.False);
        }

        [Test] public async Task EightConcurrentBlobsReportOrderedProgressAndCleanUpParts()
        {
            const string url = "https://assets.example.test";
            var paths = Enumerable.Range(0, 16).Select(i => $"art/{i}.bin").ToArray();
            var release = new ReleaseHandler();
            release.Release("parallel", new string('x', 64 * 1024), paths);
            var firstEight = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var finish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            release.BlobStarted = number =>
            {
                if (number == 8) firstEight.TrySetResult(true);
                return finish.Task;
            };
            using var client = new HttpClient(release);
            var progress = new ProgressLog();
            var sync = UpdateCache.Check(client, url, root, CancellationToken.None, progress: progress);
            try
            {
                var started = await Task.WhenAny(firstEight.Task, Task.Delay(TimeSpan.FromSeconds(5)));
                Assert.That(started, Is.SameAs(firstEight.Task));
                Assert.That(Volatile.Read(ref release.BlobRequests), Is.EqualTo(8));
                Assert.That(UpdateCache.Active(root), Is.Null);
            }
            finally
            {
                finish.TrySetResult(true);
                await sync;
            }

            Assert.That(release.BlobRequests, Is.EqualTo(paths.Length));
            Assert.That(progress.Messages.First(), Is.EqualTo("正在同步资源 0 / 16（0 / 1 MB）…"));
            Assert.That(progress.Messages.Last(), Is.EqualTo("正在同步资源 16 / 16（1 / 1 MB）…"));
            var counts = progress.Messages.Select(message => int.Parse(message.Split(' ')[1])).ToArray();
            Assert.That(counts, Is.Ordered);
            Assert.That(counts.Distinct(), Is.EqualTo(Enumerable.Range(0, paths.Length + 1)));
            var megabytes = progress.Messages.Select(message => double.Parse(message.Split('（')[1].Split(' ')[0]));
            Assert.That(megabytes, Is.Ordered);
            Assert.That(Directory.GetFiles(root, "*.part", SearchOption.AllDirectories), Is.Empty);
        }

        [Test] public async Task LongAssetPathInstallsUnderUpdatesAndKeepsTheFullManifestPin()
        {
            const string url = "https://assets.example.test";
            const string path = "Aegis_LilyMain/LilyMain_BraidFlower_DetailNormal_01.png";
            var release = new ReleaseHandler();
            release.Release("long-path", "texture", path);
            using var client = new HttpClient(release);
            string updates = Path.Combine(root, "DefaultCompany", "AnimeCS", "Updates");
            string source = UpdateCache.SourceDirectory(updates, url);
            string pin = Fingerprint(release.Manifest);
            await UpdateCache.Check(client, url, source, CancellationToken.None, pin);

            string installed = UpdateCache.Active(source, pin);
            string endpointHash = Fingerprint(Encoding.UTF8.GetBytes(url));
            Assert.That(installed, Is.EqualTo(Path.Combine(updates, "v", endpointHash.Substring(0, 16), pin.Substring(0, 16))));
            Assert.That(File.ReadAllText(Path.Combine(source, "active")), Is.EqualTo(pin));
            string differentPin = pin.Substring(0, 63) + (pin[63] == '0' ? '1' : '0');
            Assert.That(UpdateCache.Active(source, differentPin), Is.Null);
            string target = Path.GetFullPath(Path.Combine(installed, path));
            Assert.That(target.Length, Is.LessThan(240));
            Assert.That(File.ReadAllBytes(target), Is.EqualTo(release.Blob));
            Assert.That(Directory.GetFiles(updates, "*.part", SearchOption.AllDirectories), Is.Empty);
        }

        [Test] public async Task LocalPublisherFingerprintComesFromTheLocalRelease()
        {
            const string url="http://127.0.0.1:27842";
            var release=new ReleaseHandler();
            using var client=new HttpClient(release);
            release.Release("local","one");
            string path=Path.Combine(root,"publisher","current.json");
            Assert.That(UpdateCache.LocalDigest(path),Is.Null);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path,release.Manifest);
            string pin=UpdateCache.LocalDigest(path);
            Assert.That(pin,Is.EqualTo(Fingerprint(release.Manifest)));
            await UpdateCache.Check(client,url,root,CancellationToken.None,pin);
            Assert.That(UpdateCache.Active(root,pin),Is.Not.Null);
            Assert.Throws<InvalidDataException>(()=>UpdateCache.NormalizePin("invalid"));
        }
    }
}
