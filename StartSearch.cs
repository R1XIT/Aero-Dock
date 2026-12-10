using System;
using System.Collections.Generic;
using System.Data.OleDb;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace AeroDock
{
    internal sealed class StartSearchResult
    {
        internal readonly string Name, Target, Category, Keywords, FileLocation, PackageFamily;
        internal readonly bool IsApplication;

        internal StartSearchResult(string name, string target, string category, bool isApplication = false, string keywords = "",
            string fileLocation = null, string packageFamily = null)
        {
            Name = name;
            Target = target;
            Category = category;
            IsApplication = isApplication;
            Keywords = keywords;
            FileLocation = fileLocation;
            PackageFamily = packageFamily;
        }
    }

    internal sealed class StartSearch
    {
        private readonly object catalogLock = new object();
        private StartSearchResult[] applications;
        private DateTime catalogRead;

        private static readonly StartSearchResult[] Settings = {
            Setting("Параметры Windows", "", "settings настройки"),
            Setting("Wi-Fi", "network-wifi", "wifi вай фай беспроводная сеть интернет подключение"),
            Setting("Сеть и Интернет", "network-status", "network ethernet подключение"),
            Setting("Bluetooth и другие устройства", "bluetooth", "блютуз устройства"),
            Setting("Дисплей", "display", "display экран монитор яркость разрешение"),
            Setting("Звук", "sound", "sound audio громкость микрофон динамики"),
            Setting("Уведомления и действия", "notifications", "notifications"),
            Setting("Питание и спящий режим", "powersleep", "power sleep батарея энергосбережение"),
            Setting("Память устройства", "storagesense", "storage место на диске хранилище"),
            Setting("Приложения и возможности", "appsfeatures", "apps программы удалить установка"),
            Setting("Приложения по умолчанию", "defaultapps", "default apps основной браузер"),
            Setting("Автозагрузка", "startupapps", "startup автозапуск"),
            Setting("Фон", "personalization-background", "wallpaper обои рабочий стол"),
            Setting("Цвета", "colors", "colors тема оформление тёмный светлый"),
            Setting("Панель задач", "taskbar", "taskbar"),
            Setting("Дата и время", "dateandtime", "date time часы часовой пояс"),
            Setting("Язык", "regionlanguage", "language раскладка клавиатуры регион"),
            Setting("Клавиатура", "typing", "keyboard ввод"),
            Setting("Мышь", "mousetouchpad", "mouse курсор тачпад"),
            Setting("Принтеры и сканеры", "printers", "printer печать"),
            Setting("Учетные записи", "yourinfo", "account пользователь профиль"),
            Setting("Центр обновления Windows", "windowsupdate", "windows update обновления"),
            Setting("Безопасность Windows", "windowsdefender", "windows security защитник антивирус"),
            Setting("Восстановление", "recovery", "recovery сброс"),
            Setting("О системе", "about", "about характеристики компьютер")
        };

        private static StartSearchResult Setting(string name, string page, string keywords)
        {
            return new StartSearchResult(name, "ms-settings:" + page, "Параметры", keywords: keywords);
        }

        internal List<StartSearchResult> Find(string query, LaunchItem[] pinned, CancellationToken cancellation)
        {
            string[] words = query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var matches = pinned.Select(item => new StartSearchResult(item.Name, item.Target, "Приложение", true))
                .Concat(ReadApplications(cancellation)).Concat(Settings)
                .Select(result => new { Result = result, Rank = Rank(result, query, words) })
                .Where(match => match.Rank > 0)
                .OrderByDescending(match => match.Rank)
                .ThenBy(match => match.Result.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(match => match.Result)
                .GroupBy(result => result.Category + "|" + result.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(group => group.First()).Take(12).ToList();
            cancellation.ThrowIfCancellationRequested();
            var files = ReadFiles(words, cancellation);
            return matches.Concat(files).OrderByDescending(match => Rank(match, query, words)).ToList();
        }

        private static int Rank(StartSearchResult result, string query, string[] words)
        {
            CompareInfo comparer = CultureInfo.CurrentCulture.CompareInfo;
            const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            if (comparer.Compare(result.Name, query, options) == 0) return 4;
            if (comparer.IsPrefix(result.Name, query, options)) return 3;
            if (words.All(word => comparer.IndexOf(result.Name, word, options) >= 0)) return 2;
            string searchable = result.Name + " " + result.Keywords;
            return words.All(word => comparer.IndexOf(searchable, word, options) >= 0) ? 1 : 0;
        }

        private StartSearchResult[] ReadApplications(CancellationToken cancellation)
        {
            lock (catalogLock)
            {
                cancellation.ThrowIfCancellationRequested();
                if (applications != null && DateTime.UtcNow - catalogRead < TimeSpan.FromMinutes(2)) return applications;
                var results = new List<StartSearchResult>();
                var shortcuts = Desktop.StartMenuShortcuts().ToLookup(Path.GetFileNameWithoutExtension, StringComparer.CurrentCultureIgnoreCase);
                ReadShellFolder("shell:AppsFolder", "shell:AppsFolder\\", "Приложение", shortcuts, results);
                ReadShellFolder("shell:ControlPanelFolder", "shell:", "Панель управления", null, results);
                applications = results.ToArray();
                catalogRead = DateTime.UtcNow;
                return applications;
            }
        }

        private static void ReadShellFolder(string folder, string prefix, string category, ILookup<string, string> shortcuts,
            List<StartSearchResult> results)
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType == null) return;
            dynamic shell = null, container = null, items = null;
            try
            {
                shell = Activator.CreateInstance(shellType);
                container = shell.NameSpace(folder);
                if (container == null) return;
                items = container.Items();
                int count = items.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic item = items.Item(i);
                    if (item == null) continue;
                    try
                    {
                        string name = item.Name, path = item.Path;
                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path)) continue;
                        bool isApplication = shortcuts != null;
                        string file = File.Exists(path) ? path : null;
                        string package = null;
                        if (isApplication)
                        {
                            package = item.ExtendedProperty("System.AppUserModel.PackageFamilyName") as string;
                            int separator = path.IndexOf('!');
                            if (string.IsNullOrEmpty(package) && separator > 0 && path.Substring(0, separator).Contains("_"))
                                package = path.Substring(0, separator);
                            if (string.IsNullOrEmpty(package) && file == null)
                            {
                                string targetPath = item.ExtendedProperty("System.Link.TargetParsingPath") as string;
                                var candidates = shortcuts[name].ToArray();
                                if (candidates.Length == 1) file = candidates[0];
                                else if (File.Exists(targetPath)) file = targetPath;
                            }
                        }
                        results.Add(new StartSearchResult(name, File.Exists(path) ? path : prefix + path, category,
                            isApplication, fileLocation: file, packageFamily: package));
                    }
                    finally { Marshal.ReleaseComObject(item); }
                }
            }
            catch (COMException) { }
            finally
            {
                if (items != null) Marshal.ReleaseComObject(items);
                if (container != null) Marshal.ReleaseComObject(container);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
        }

        private static List<StartSearchResult> ReadFiles(string[] words, CancellationToken cancellation)
        {
            var results = new List<StartSearchResult>();
            try
            {
                using (var connection = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties=\"Application=Windows\""))
                using (var command = connection.CreateCommand())
                {
                    connection.Open();
                    command.CommandTimeout = 2;
                    command.CommandText = "SELECT TOP 128 System.ItemNameDisplay, System.ItemUrl FROM SYSTEMINDEX " +
                        "WHERE SCOPE='file:' AND System.FileExtension <> '.lnk' AND System.FileExtension <> '.url' " +
                        "AND System.FileExtension <> '.ini' AND " +
                        string.Join(" AND ", words.Select(word => "System.FileName LIKE '%" + word.Replace("'", "''") + "%'")) +
                        " ORDER BY System.DateModified DESC";
                    using (var reader = command.ExecuteReader())
                    {
                        while (results.Count < 8 && reader.Read())
                        {
                            cancellation.ThrowIfCancellationRequested();
                            if (reader.IsDBNull(0) || reader.IsDBNull(1)) continue;
                            string url = reader.GetString(1);
                            Uri uri;
                            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || !uri.IsFile) continue;
                            string path = uri.LocalPath;
                            if (!File.Exists(path)) continue;
                            results.Add(new StartSearchResult(reader.GetString(0), path, "Файл"));
                        }
                    }
                }
            }
            catch (OleDbException) { }
            catch (InvalidOperationException) { }
            return results;
        }
    }
}
