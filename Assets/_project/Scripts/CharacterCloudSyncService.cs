using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using R3;
using UnityEngine;
using UnityEngine.Networking;

namespace CharacterCreation
{
    /// <summary>Синхронизация только пользовательской папки персонажей с папкой приложения на Диске.</summary>
    internal sealed class CharacterCloudSyncService : IDisposable
    {
        private const string ApiRoot = "https://cloud-api.yandex.net/v1/disk/resources";
        private const int PageSize = 100;
        private readonly string _localRoot = Path.Combine(Application.streamingAssetsPath, "Персонажи");
        private readonly string _stateRoot = Path.Combine(Application.persistentDataPath, "CharacterCloudSync");
        private readonly Dictionary<string, RemoteFile> _remote = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _local = new(StringComparer.OrdinalIgnoreCase);
        private readonly CancellationToken _cancellation;
        private string _token;
        private string _remoteRoot;
        private string _displayRemotePath;
        private SyncManifest _manifest;
        private int _uploaded;
        private int _downloaded;
        private int _conflicts;
        private readonly Subject<string> _progress = new();
        private int _currentFile;
        private int _totalFiles;

        public Observable<string> Progress => _progress;

        public CharacterCloudSyncService(CancellationToken cancellation) => _cancellation = cancellation;

        public async Task<string> Synchronize()
        {
            _progress.OnNext("Подготовка синхронизации…");
            ReadConfiguration();
            Directory.CreateDirectory(_localRoot);
            Directory.CreateDirectory(_stateRoot);
            _manifest = LoadManifest();
            _progress.OnNext("Подключение к Яндекс Диску…");
            await EnsureRemoteDirectory(_remoteRoot);
            _progress.OnNext("Получение списка файлов на Диске…");
            await ReadRemoteDirectory(_remoteRoot, string.Empty);
            _progress.OnNext("Поиск локальных персонажей…");
            ReadLocalDirectory(_localRoot, string.Empty);
            var paths = new HashSet<string>(_remote.Keys, StringComparer.OrdinalIgnoreCase);
            paths.UnionWith(_local.Keys);
            _totalFiles = paths.Count;
            foreach (var path in paths)
            {
                _cancellation.ThrowIfCancellationRequested();
                _currentFile++;
                ReportFile("Проверка", path);
                _local.TryGetValue(path, out var localPath);
                _remote.TryGetValue(path, out var remoteFile);
                await SynchronizeFile(path, localPath, remoteFile);
            }
            return $"Синхронизация завершена: отправлено {_uploaded}, получено {_downloaded}, конфликтов {_conflicts}." +
                   (string.IsNullOrEmpty(_displayRemotePath) ? string.Empty : $" Папка на Диске: {_displayRemotePath}.") +
                   (_conflicts > 0 ? $" Облачные копии сохранены в {_stateRoot}/Conflicts." : string.Empty);
        }

        private void ReadConfiguration()
        {
            var file = Path.Combine(Application.streamingAssetsPath, "OAuthToken.json");
            if (!File.Exists(file)) throw new InvalidOperationException("Файл OAuthToken.json не найден; синхронизация отключена.");
            CloudConfig config;
            try { config = JsonConvert.DeserializeObject<CloudConfig>(File.ReadAllText(file)); }
            catch (Exception exception) when (exception is JsonException || exception is IOException)
            { throw new InvalidOperationException("Не удалось прочитать настройки Яндекс Диска."); }
            if (config == null || !config.enabled) throw new InvalidOperationException("Синхронизация отключена в OAuthToken.json.");
            if (string.IsNullOrWhiteSpace(config.oauthToken)) throw new InvalidOperationException("В OAuthToken.json не указан токен.");
            var root = (config.remoteFolder ?? string.Empty).Trim().Replace('\\', '/').TrimEnd('/');
            if (!(root == "app:" || root.StartsWith("app:/", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("remoteFolder должен указывать на папку приложения Яндекс Диска (app:/...).");
            foreach (var part in root.Substring(4).Split('/'))
                if (part == "." || part == "..") throw new InvalidOperationException("Некорректный путь remoteFolder.");
            _remoteRoot = root == "app:" ? "app:/" : root;
            _token = config.oauthToken.Trim();
        }

        private async Task EnsureRemoteDirectory(string path)
        {
            var current = "app:/";
            foreach (var part in path.Substring(5).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!IsSafeName(part)) throw new InvalidOperationException("Некорректное имя папки на Диске.");
                current = CombineRemote(current, part);
                using var request = new UnityWebRequest(ApiRoot + "?path=" + UnityWebRequest.EscapeURL(current), UnityWebRequest.kHttpVerbPUT);
                request.downloadHandler = new DownloadHandlerBuffer();
                await SendApi(request);
                if (request.responseCode != 201 && request.responseCode != 409)
                    throw ApiError("создать папку на Диске", request);
            }
        }

        private async Task ReadRemoteDirectory(string remotePath, string relative)
        {
            var offset = 0;
            while (true)
            {
                var url = ApiRoot + "?path=" + UnityWebRequest.EscapeURL(remotePath) + $"&limit={PageSize}&offset={offset}";
                using var request = UnityWebRequest.Get(url);
                await SendApi(request);
                if (request.result != UnityWebRequest.Result.Success) throw ApiError("прочитать папку Диска", request);
                JObject response;
                try { response = JObject.Parse(request.downloadHandler.text); }
                catch (JsonException) { throw new InvalidOperationException("Яндекс Диск вернул некорректный список файлов."); }
                if (string.IsNullOrEmpty(relative)) _displayRemotePath = (string)response["path"];
                var items = response["_embedded"]?["items"] as JArray;
                if (items == null) throw new InvalidOperationException("Указанный путь на Диске не является папкой.");
                foreach (var item in items)
                {
                    var name = (string)item["name"];
                    var type = (string)item["type"];
                    if (type == "file" && !IsCharacterFile(name)) continue;
                    if (!IsSafeName(name)) throw new InvalidOperationException("На Диске найдено недопустимое имя файла или папки.");
                    if (name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                    var childRelative = string.IsNullOrEmpty(relative) ? name : relative + "/" + name;
                    var childPath = CombineRemote(remotePath, name);
                    if (type == "dir") await ReadRemoteDirectory(childPath, childRelative);
                    else if (type == "file")
                    {
                        var hash = (string)item["md5"];
                        if (string.IsNullOrWhiteSpace(hash)) throw new InvalidOperationException("Не удалось получить контрольную сумму файла на Диске.");
                        if (_remote.ContainsKey(childRelative)) throw new InvalidOperationException("На Диске есть совпадающие имена файлов.");
                        _remote.Add(childRelative, new RemoteFile { Path = childPath, Hash = hash });
                    }
                }
                offset += items.Count;
                var total = (int?)response["_embedded"]?["total"];
                if (items.Count == 0 || (total.HasValue ? offset >= total.Value : items.Count < PageSize)) break;
            }
        }

        private void ReadLocalDirectory(string directory, string relative)
        {
            foreach (var child in Directory.EnumerateFileSystemEntries(directory))
            {
                _cancellation.ThrowIfCancellationRequested();
                var name = Path.GetFileName(child);
                if (!IsSafeName(name)) throw new InvalidOperationException("Найдено недопустимое имя локального файла.");
                if (name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                var attributes = File.GetAttributes(child);
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                var childRelative = string.IsNullOrEmpty(relative) ? name : relative + "/" + name;
                if ((attributes & FileAttributes.Directory) != 0) ReadLocalDirectory(child, childRelative);
                else if (IsCharacterFile(name))
                {
                    if (_local.ContainsKey(childRelative)) throw new InvalidOperationException("Найдены совпадающие имена локальных файлов.");
                    _local.Add(childRelative, child);
                }
            }
        }

        private async Task SynchronizeFile(string relative, string localPath, RemoteFile remote)
        {
            var localHash = localPath == null ? null : HashFile(localPath);
            var baseline = _manifest.entries.Find(entry => string.Equals(entry.path, relative, StringComparison.OrdinalIgnoreCase));
            if (remote == null && localPath != null)
            {
                ReportFile("Загрузка на Диск", relative);
                var remotePath = RemotePath(relative);
                await EnsureRemoteDirectory(RemoteParent(remotePath));
                await Upload(localPath, remotePath, false, localHash);
                SaveBaseline(relative, localHash);
                _uploaded++;
                return;
            }
            if (remote != null && localPath == null)
            {
                ReportFile("Скачивание с Диска", relative);
                if (await Download(relative, remote, null, false)) { SaveBaseline(relative, remote.Hash); _downloaded++; }
                return;
            }
            if (remote == null) return;
            if (EqualHash(localHash, remote.Hash)) { SaveBaseline(relative, remote.Hash); return; }
            if (baseline == null || ( !EqualHash(localHash, baseline.hash) && !EqualHash(remote.Hash, baseline.hash)))
            {
                ReportFile("Сохранение конфликтующей версии", relative);
                await Download(relative, remote, localHash, true);
                return;
            }
            if (EqualHash(localHash, baseline.hash))
            {
                ReportFile("Скачивание с Диска", relative);
                if (await Download(relative, remote, localHash, false)) { SaveBaseline(relative, remote.Hash); _downloaded++; }
                return;
            }
            var currentRemoteHash = await GetRemoteHash(remote.Path);
            if (!EqualHash(currentRemoteHash, remote.Hash))
            {
                if (string.IsNullOrEmpty(currentRemoteHash)) _conflicts++;
                else
                {
                    ReportFile("Сохранение конфликтующей версии", relative);
                    await Download(relative, new RemoteFile { Path = remote.Path, Hash = currentRemoteHash }, localHash, true);
                }
                return;
            }
            ReportFile("Загрузка на Диск", relative);
            await Upload(localPath, remote.Path, true, localHash);
            SaveBaseline(relative, localHash);
            _uploaded++;
        }

        private async Task<string> GetRemoteHash(string path)
        {
            using var request = UnityWebRequest.Get(ApiRoot + "?path=" + UnityWebRequest.EscapeURL(path));
            await SendApi(request);
            if (request.responseCode == 404) return null;
            if (request.result != UnityWebRequest.Result.Success) throw ApiError("проверить файл на Диске", request);
            try { return (string)JObject.Parse(request.downloadHandler.text)["md5"]; }
            catch (JsonException) { throw new InvalidOperationException("Яндекс Диск вернул некорректные данные файла."); }
        }

        private async Task Upload(string localPath, string remotePath, bool overwrite, string expectedHash)
        {
            var temporary = Path.Combine(_stateRoot, Guid.NewGuid().ToString("N") + ".upload");
            try
            {
                File.Copy(localPath, temporary);
                if (!EqualHash(HashFile(temporary), expectedHash)) throw new InvalidOperationException("Локальный файл изменился во время синхронизации. Запустите её ещё раз.");
                var url = ApiRoot + "/upload?path=" + UnityWebRequest.EscapeURL(remotePath) + "&overwrite=" + (overwrite ? "true" : "false");
                var link = await GetTransferLink(url);
                using var request = new UnityWebRequest(link, UnityWebRequest.kHttpVerbPUT);
                request.uploadHandler = new UploadHandlerFile(temporary);
                request.downloadHandler = new DownloadHandlerBuffer();
                await Send(request);
                if (request.result != UnityWebRequest.Result.Success) throw ApiError("загрузить файл", request);
                for (var attempt = 0; attempt < 10; attempt++)
                {
                    if (EqualHash(await GetRemoteHash(remotePath), expectedHash)) return;
                    await Task.Delay(500, _cancellation);
                }
                throw new InvalidOperationException("Не удалось подтвердить загрузку файла на Диск. Запустите синхронизацию ещё раз.");
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private async Task<bool> Download(string relative, RemoteFile remote, string expectedLocalHash, bool conflict)
        {
            var link = await GetTransferLink(ApiRoot + "/download?path=" + UnityWebRequest.EscapeURL(remote.Path));
            var destination = LocalPath(relative);
            EnsureSafeLocalDirectory(relative);
            var temporary = destination + ".sync-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using var request = UnityWebRequest.Get(link);
                request.downloadHandler = new DownloadHandlerFile(temporary) { removeFileOnAbort = true };
                await Send(request);
                if (request.result != UnityWebRequest.Result.Success) throw ApiError("скачать файл", request);
                if (!EqualHash(HashFile(temporary), remote.Hash)) throw new InvalidOperationException("Облачный файл изменился во время скачивания. Запустите синхронизацию ещё раз.");
                var currentHash = File.Exists(destination) ? HashFile(destination) : null;
                if (conflict || !EqualHash(currentHash, expectedLocalHash))
                {
                    var conflictRoot = Path.Combine(_stateRoot, "Conflicts", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
                    var conflictPath = Path.Combine(conflictRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(conflictPath));
                    File.Copy(temporary, conflictPath);
                    _conflicts++;
                    return false;
                }
                if (File.Exists(destination)) File.Replace(temporary, destination, null);
                else File.Move(temporary, destination);
                return true;
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private async Task<string> GetTransferLink(string apiUrl)
        {
            using var request = UnityWebRequest.Get(apiUrl);
            await SendApi(request);
            if (request.result != UnityWebRequest.Result.Success) throw ApiError("получить ссылку для передачи файла", request);
            string href;
            try { href = (string)JObject.Parse(request.downloadHandler.text)["href"]; }
            catch (JsonException) { throw new InvalidOperationException("Яндекс Диск вернул некорректную ссылку."); }
            if (!Uri.TryCreate(href, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException("Яндекс Диск вернул некорректную ссылку.");
            return href;
        }

        private async Task SendApi(UnityWebRequest request)
        {
            request.SetRequestHeader("Authorization", "OAuth " + _token);
            request.SetRequestHeader("Accept", "application/json");
            await Send(request);
        }

        private async Task Send(UnityWebRequest request)
        {
            request.timeout = 60;
            var operation = request.SendWebRequest();
            while (!operation.isDone)
            {
                if (_cancellation.IsCancellationRequested) { request.Abort(); _cancellation.ThrowIfCancellationRequested(); }
                await Task.Yield();
            }
            _cancellation.ThrowIfCancellationRequested();
        }

        private SyncManifest LoadManifest()
        {
            var path = Path.Combine(_stateRoot, "manifest.json");
            if (!File.Exists(path)) return new SyncManifest { remoteRoot = _remoteRoot };
            try
            {
                var manifest = JsonConvert.DeserializeObject<SyncManifest>(File.ReadAllText(path));
                if (manifest?.entries != null && manifest.remoteRoot == _remoteRoot) return manifest;
            }
            catch (JsonException) { }
            return new SyncManifest { remoteRoot = _remoteRoot };
        }

        private void SaveBaseline(string path, string hash)
        {
            var entry = _manifest.entries.Find(item => string.Equals(item.path, path, StringComparison.OrdinalIgnoreCase));
            if (entry == null) { entry = new SyncEntry { path = path }; _manifest.entries.Add(entry); }
            if (EqualHash(entry.hash, hash)) return;
            entry.hash = hash;
            var file = Path.Combine(_stateRoot, "manifest.json");
            var temp = file + ".tmp";
            File.WriteAllText(temp, JsonConvert.SerializeObject(_manifest));
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }

        private string RemotePath(string relative) => CombineRemote(_remoteRoot, relative);
        private static string RemoteParent(string path)
        {
            var index = path.LastIndexOf('/');
            return index <= 4 ? "app:/" : path.Substring(0, index);
        }
        private static string CombineRemote(string parent, string child) => parent.TrimEnd('/') + "/" + child;
        private string LocalPath(string relative) => Path.Combine(_localRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        private void EnsureSafeLocalDirectory(string relative)
        {
            var parts = relative.Split('/');
            var directory = _localRoot;
            for (var index = 0; index < parts.Length - 1; index++)
            {
                directory = Path.Combine(directory, parts[index]);
                if (Directory.Exists(directory))
                {
                    if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidOperationException("Папка персонажей содержит ссылку на другую папку; синхронизация остановлена.");
                }
                else Directory.CreateDirectory(directory);
            }
        }
        private static bool EqualHash(string first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
        private static bool IsCharacterFile(string name) => !string.IsNullOrEmpty(name) && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
        private static bool IsSafeName(string name) => !string.IsNullOrWhiteSpace(name) && name != "." && name != ".." &&
            !name.EndsWith(".", StringComparison.Ordinal) && !name.EndsWith(" ", StringComparison.Ordinal) &&
            name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name.IndexOf('/') < 0 && name.IndexOf('\\') < 0 && name.IndexOf(':') < 0;
        private static string HashFile(string path)
        {
            using var stream = File.OpenRead(path);
            using var md5 = MD5.Create();
            return BitConverter.ToString(md5.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        private static Exception ApiError(string action, UnityWebRequest request)
        {
            if (request.responseCode == 0 && !string.IsNullOrEmpty(request.error) &&
                request.error.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0)
                return new InvalidOperationException($"Не удалось {action}: время ожидания соединения истекло.");
            return new InvalidOperationException($"Не удалось {action}: ошибка сети или HTTP {request.responseCode}.");
        }

        private void ReportFile(string operation, string path) => _progress.OnNext($"{operation} ({_currentFile}/{_totalFiles}): {path}");

        public void Dispose() => _progress.Dispose();

        private sealed class CloudConfig { public bool enabled; public string oauthToken; public string remoteFolder; }
        private sealed class RemoteFile { public string Path; public string Hash; }
        private sealed class SyncEntry { public string path; public string hash; }
        private sealed class SyncManifest { public string remoteRoot; public List<SyncEntry> entries = new(); }
    }
}
