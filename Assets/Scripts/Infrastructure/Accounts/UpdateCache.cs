using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AnimeCS.Networking;
using UnityEngine;

namespace AnimeCS.Accounts
{
    internal static class UpdateCache
    {
        [Serializable] private sealed class Manifest {public int schema;public string version;public Entry[] files;}
        [Serializable] private sealed class Entry {public string path,sha256;public long size;}
        private const int ManifestLimit = 4 * 1024 * 1024;
        private const int FolderHashLength = 16;

        internal static string SourceDirectory(string root,string endpoint)
        {
            using var sha = SHA256.Create();
            string digest = Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(endpoint)));
            return Path.Combine(root, "v", digest.Substring(0, FolderHashLength));
        }

        private static string VersionFolder(string root, string digest) =>
            Path.Combine(root, digest.Substring(0, FolderHashLength));

        internal static string Active(string root, string pin = null)
        {
            string pointer=Path.Combine(root,"active");
            if(!File.Exists(pointer)) return null;
            string key=File.ReadAllText(pointer);
            if (!IsHash(key) || (pin != null && key != pin)) return null;
            string folder = VersionFolder(root, key);
            if (Directory.Exists(folder)) return folder;
            string legacyFolder = Path.Combine(root, key);
            return Directory.Exists(legacyFolder) ? legacyFolder : null;
        }

        private static bool IsHash(string hash) => hash!=null && hash.Length==64 && hash.All(c=>
            c>='0' && c<='9' || c>='a' && c<='f');
        private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
        internal static string NormalizePin(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            string digest = value.Trim().ToLowerInvariant();
            if (!IsHash(digest)) throw new InvalidDataException("本地配置的更新清单 SHA-256 无效");
            return digest;
        }

        internal static string LocalDigest(string path)
        {
            try
            {
                using var manifest = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (manifest.Length > ManifestLimit) throw new InvalidDataException("本机发布清单过大");
                using var sha = SHA256.Create();
                return Hex(sha.ComputeHash(manifest));
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }
        private static bool Valid(Entry item)
        {
            if(item==null || !IsHash(item.sha256) || item.size<0 || string.IsNullOrEmpty(item.path) ||
                item.path.Length>240 || item.path.IndexOfAny(new[]{'\\',':','<','>','"','|','?','*'})>=0) return false;
            foreach(string part in item.path.Split('/'))
            {
                string name=part.Split('.')[0].ToUpperInvariant();
                if(part.Length==0 || part=="." || part==".." || part.EndsWith(".") || part.EndsWith(" ") ||
                    part.Any(char.IsControl) || name=="AUX" || name=="PRN" || name=="NUL" || name=="CON" ||
                    (name.Length==4 && (name.StartsWith("COM") || name.StartsWith("LPT")) && char.IsDigit(name[3]))) return false;
            }
            return true;
        }

        internal static async Task<string> Check(HttpClient http,string url,string root,CancellationToken cancel,
            string publisherDigest = null,bool allowPrivateHttp = false,bool allowDirectHttp = false,IProgress<string> progress = null)
        {
            url = ServiceEndpoint.Resolve(url,27842,allowPrivateHttp,allowDirectHttp);
            publisherDigest = NormalizePin(publisherDigest);
            byte[] manifest;
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                deadline.CancelAfter(ServiceEndpoint.ApiTimeout);
                using var response = await http.GetAsync(url+"/v1/manifest",HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NoContent)
                    return Active(root,publisherDigest) == null ? "已就绪，使用内置资源" : "继续使用已验证的缓存资源";
                response.EnsureSuccessStatusCode();
                if (publisherDigest == null && new Uri(url).Scheme != Uri.UriSchemeHttps)
                    throw new InvalidDataException("HTTP 更新需要发布者另行提供的清单 SHA-256");
                manifest = await ReadManifest(response.Content,deadline.Token).ConfigureAwait(false);
            }
            using var sha=SHA256.Create();
            string digest=Hex(sha.ComputeHash(manifest));
            if (publisherDigest != null && digest != publisherDigest)
                throw new InvalidDataException("更新清单与受信发布指纹不匹配");
            var data=JsonUtility.FromJson<Manifest>(Encoding.UTF8.GetString(manifest));
            if(data?.schema!=1 || data.files==null || data.files.Length>10000 || string.IsNullOrEmpty(data.version) ||
                data.files.Any(x=>!Valid(x)) || data.files.Select(x=>x.path).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=data.files.Length)
                throw new InvalidDataException("更新清单无效");
            string ready = "资源版本 " + data.version + " 已就绪";
            if (Active(root, digest) != null) return ready;

            string versionRoot=VersionFolder(root,digest);
            string pointer=Path.Combine(root,"active");
            // A removed version directory leaves a dangling pointer. Clear it before exposing a partial repair.
            if (!Directory.Exists(versionRoot) && File.Exists(pointer) && File.ReadAllText(pointer) == digest)
                File.Delete(pointer);
            Directory.CreateDirectory(versionRoot);
            var tracker = progress == null ? null : new SyncProgress(progress, data.files);
            await SyncFiles(http, url, versionRoot, data.files, tracker, cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            string temporary=pointer+"."+Guid.NewGuid().ToString("N");
            try
            {
                if(!File.Exists(pointer) || File.ReadAllText(pointer)!=digest)
                {
                    File.WriteAllText(temporary,digest);
                    Install(temporary,pointer);
                }
            }
            finally {if(File.Exists(temporary)) File.Delete(temporary);}
            return ready;
        }

        private sealed class SyncProgress
        {
            private const double BytesPerMB = 1024d * 1024d;
            private readonly IProgress<string> progress;
            private readonly int fileCount;
            private readonly long totalBytes;
            private readonly object gate = new object();
            private readonly Stopwatch sinceReport = Stopwatch.StartNew();
            private int filesReady;
            private long syncedBytes;

            internal SyncProgress(IProgress<string> progress, Entry[] files)
            {
                this.progress = progress;
                fileCount = files.Length;
                totalBytes = files.Sum(file => file.size);
                Report();
            }

            internal void BytesWritten(int count)
            {
                lock (gate)
                {
                    syncedBytes += count;
                    if (sinceReport.ElapsedMilliseconds >= 100) Report();
                }
            }

            internal void FileReady(long cachedBytes = 0)
            {
                lock (gate)
                {
                    syncedBytes += cachedBytes;
                    filesReady++;
                    Report();
                }
            }

            private void Report()
            {
                progress.Report($"正在同步资源 {filesReady} / {fileCount}（{syncedBytes / BytesPerMB:0.#} / {totalBytes / BytesPerMB:0.#} MB）…");
                sinceReport.Restart();
            }
        }

        private static async Task SyncFiles(HttpClient http, string url, string versionRoot, Entry[] files,
            SyncProgress progress, CancellationToken cancel)
        {
            using var slots = new SemaphoreSlim(8, 8);
            using var sync = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            async Task SyncFile(Entry item)
            {
                await slots.WaitAsync(sync.Token).ConfigureAwait(false);
                try
                {
                    sync.Token.ThrowIfCancellationRequested();
                    string target = Path.Combine(versionRoot, item.path);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    await EnsureBlob(http, url, item, versionRoot, target, sync.Token, progress).ConfigureAwait(false);
                }
                catch (OperationCanceledException e) when (!sync.IsCancellationRequested)
                {
                    sync.Cancel();
                    throw new TimeoutException($"资源下载超时：{item.path}", e);
                }
                catch
                {
                    sync.Cancel();
                    throw;
                }
                finally { slots.Release(); }
            }

            await Task.WhenAll(files.Select(SyncFile)).ConfigureAwait(false);
        }

        private static async Task<byte[]> ReadManifest(HttpContent content,CancellationToken cancel)
        {
            if(content.Headers.ContentLength>ManifestLimit) throw new InvalidDataException("更新清单过大");
            using var stream=await content.ReadAsStreamAsync();
            using var bytes=new MemoryStream();
            byte[] buffer=new byte[16384];
            int count;
            while((count=await stream.ReadAsync(buffer,0,buffer.Length,cancel).ConfigureAwait(false))>0)
            {
                if(bytes.Length+count>ManifestLimit) throw new InvalidDataException("更新清单过大");
                bytes.Write(buffer,0,count);
            }
            return bytes.ToArray();
        }

        private static void Install(string source,string destination)
        {
            if(!File.Exists(destination))
            {
                try {File.Move(source,destination);return;}
                catch(IOException) when(File.Exists(destination)) {}
            }
            File.Replace(source,destination,null);
        }

        private static async Task EnsureBlob(HttpClient http,string url,Entry item,string versionRoot,string target,
            CancellationToken cancel, SyncProgress progress)
        {
            using var sha=SHA256.Create();
            if(File.Exists(target) && new FileInfo(target).Length==item.size)
            {
                bool valid=await Task.Run(()=>{using var f=File.OpenRead(target);return Hex(sha.ComputeHash(f))==item.sha256;},cancel).ConfigureAwait(false);
                if(valid)
                {
                    progress?.FileReady(item.size);
                    return;
                }
            }
            // ResponseHeadersRead ends HttpClient.Timeout at the headers. Keep the deadline through the body.
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            deadline.CancelAfter(http.Timeout);
            var download = deadline.Token;
            using var response=await http.GetAsync(url+"/v1/blobs/"+item.sha256,HttpCompletionOption.ResponseHeadersRead,download).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            string temporary = Path.Combine(versionRoot, Guid.NewGuid().ToString("N").Substring(0, 12) + ".part");
            var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
            bool installed = false;
            try
            {
                using(output)
                {
                    byte[] buffer=new byte[65536];long total=0;
                    int count;
                    while((count=await stream.ReadAsync(buffer,0,buffer.Length,download).ConfigureAwait(false))>0)
                    {
                        total+=count;
                        if(total>item.size) throw new InvalidDataException("下载长度校验失败");
                        sha.TransformBlock(buffer,0,count,null,0);
                        await output.WriteAsync(buffer,0,count,download).ConfigureAwait(false);
                        progress?.BytesWritten(count);
                    }
                    sha.TransformFinalBlock(Array.Empty<byte>(),0,0);
                    if(total!=item.size || Hex(sha.Hash)!=item.sha256) throw new InvalidDataException("下载内容校验失败");
                }
                download.ThrowIfCancellationRequested();
                Install(temporary,target);
                installed = true;
                progress?.FileReady();
            }
            finally { if (!installed) File.Delete(temporary); }
        }
    }
}
