using System.Globalization;
using Planstash.Core;

namespace Planstash.Desktop;

/// <summary>
/// Every text the window shows. Members are required, so a new language that misses one does not compile.
/// To add a language, add an instance and list it in <see cref="All"/>.
/// </summary>
public sealed class Strings
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required CultureInfo Culture { get; init; }

    public required string AddFolder { get; init; }
    public required string ScanNow { get; init; }
    public required string NewPlan { get; init; }
    public required string AllRepositories { get; init; }
    public required string SearchHint { get; init; }
    public required string MissingFiles { get; init; }
    public required string NoteHint { get; init; }
    public required string OpenInEditor { get; init; }
    public required string SaveAsMarkdown { get; init; }
    public required string UseFileStatus { get; init; }
    public required string StatusHistory { get; init; }
    public required string AgentAccesses { get; init; }
    public required string MarkOpen { get; init; }
    public required string MarkClosed { get; init; }
    public required string ChooseFolder { get; init; }
    public required string Title { get; init; }
    public required string Save { get; init; }
    public required string ShowWindow { get; init; }
    public required string Quit { get; init; }

    public required string AllPlans { get; init; }
    public required string StatusLabel { get; init; }
    public required string Repositories { get; init; }
    public required string Export { get; init; }
    public required string Cancel { get; init; }
    public required string Repository { get; init; }
    public required string MarkdownPlan { get; init; }
    public required string StoredInApp { get; init; }
    public required string SelectPlan { get; init; }
    public required string NoMatches { get; init; }
    public required string EmptyTitle { get; init; }
    public required string EmptyBody { get; init; }
    public required string ConnectAgent { get; init; }
    public required string ConnectAgentBody { get; init; }
    public required string CopyConfig { get; init; }
    public required string Settings { get; init; }
    public required string General { get; init; }
    public required string Folders { get; init; }
    public required string Agents { get; init; }
    public required string Appearance { get; init; }
    public required string SystemTheme { get; init; }
    public required string LightTheme { get; init; }
    public required string DarkTheme { get; init; }
    public required string LanguageLabel { get; init; }
    public required string AutoScan { get; init; }
    public required string AutoScanBody { get; init; }
    public required string Database { get; init; }
    public required string DatabaseHint { get; init; }
    public required string ShowInFiles { get; init; }
    public required string Remove { get; init; }
    public required string RemoveTitle { get; init; }
    public required string RemoveBody { get; init; }
    public required string ScanRules { get; init; }
    public required string ScanRulesFiles { get; init; }
    public required string ScanRulesSkipped { get; init; }
    public required string ScanRulesReadOnly { get; init; }
    public required string AgentTools { get; init; }

    public required string Open { get; init; }
    public required string InProgress { get; init; }
    public required string Closed { get; init; }
    public required string Cancelled { get; init; }
    public required string Unknown { get; init; }

    public required string NoRepository { get; init; }
    public required string AppRecord { get; init; }
    public required string FileMissing { get; init; }
    public required string SourceUnavailable { get; init; }
    public required string FileUnreadable { get; init; }
    public required string You { get; init; }
    public required string File { get; init; }
    public required string NoFileToOpen { get; init; }
    public required string ChangedMeanwhile { get; init; }

    public required Func<int, string> PlansShown { get; init; }
    public required Func<string, string> FileStatusIs { get; init; }
    public required Func<string, string> LastScan { get; init; }
    public required Func<int, string, string> Warnings { get; init; }
    public required Func<string, string> Created { get; init; }
    public required Func<int, string, string> ManyMarked { get; init; }

    // History lines: actor first.
    public required Func<string, string, string> Added { get; init; }
    public required Func<string, string> ClosedBy { get; init; }
    public required Func<string, string> CancelledBy { get; init; }
    public required Func<string, string, string> Reopened { get; init; }
    public required Func<string, string, string, string> Changed { get; init; }
    public required Func<string, string> Read { get; init; }

    public string Status(string value) => value switch
    {
        PlanStatus.Open => Open,
        PlanStatus.InProgress => InProgress,
        PlanStatus.Closed => Closed,
        PlanStatus.Cancelled => Cancelled,
        _ => Unknown,
    };

    public static readonly Strings Turkish = new()
    {
        Code = "tr",
        Name = "Türkçe",
        Culture = CultureInfo.GetCultureInfo("tr-TR"),
        AddFolder = "Klasör ekle…",
        ScanNow = "Şimdi tara",
        NewPlan = "Yeni plan…",
        AllRepositories = "Tüm repolar",
        SearchHint = "Başlık, repo veya yol ara",
        MissingFiles = "Kayıp dosyalar",
        NoteHint = "Not (isteğe bağlı)",
        OpenInEditor = "Editörde aç",
        SaveAsMarkdown = "Markdown olarak kaydet…",
        UseFileStatus = "Dosyadaki durumu kullan",
        StatusHistory = "Durum geçmişi",
        AgentAccesses = "Ajan erişimleri",
        MarkOpen = "Seçilenleri Açık işaretle",
        MarkClosed = "Seçilenleri Kapandı işaretle",
        ChooseFolder = "Repo ana klasörünü seç",
        Title = "Başlık",
        Save = "Kaydet",
        ShowWindow = "Planstash'i göster",
        Quit = "Çıkış",
        AllPlans = "Tüm planlar",
        StatusLabel = "Durum",
        Repositories = "Repolar",
        Export = "Dışa aktar…",
        Cancel = "Vazgeç",
        Repository = "Repo",
        MarkdownPlan = "Plan (Markdown)",
        StoredInApp = "Uygulamada saklanır; repoya dosya yazılmaz.",
        SelectPlan = "Okumak için bir plan seç.",
        NoMatches = "Bu filtreye uyan plan yok.",
        EmptyTitle = "Planlarını tek listede topla",
        EmptyBody = "Repolarının bulunduğu ana klasörü seç. Planstash içindeki Markdown planlarını bulur; taranan klasöre hiçbir şey yazmaz.",
        ConnectAgent = "Bir ajan bağla (isteğe bağlı)",
        ConnectAgentBody = "Claude ve Codex planlarını yerel MCP sunucusu üzerinden okuyup güncelleyebilir.",
        CopyConfig = "Ayarı kopyala",
        Settings = "Ayarlar",
        General = "Genel",
        Folders = "Klasörler",
        Agents = "Ajanlar",
        Appearance = "Görünüm",
        SystemTheme = "Sistem",
        LightTheme = "Açık",
        DarkTheme = "Koyu",
        LanguageLabel = "Dil",
        AutoScan = "Otomatik tarama",
        AutoScanBody = "Klasörlerdeki değişiklikleri izle ve pencere öne geldiğinde yeniden tara.",
        Database = "Katalog veritabanı",
        DatabaseHint = "Başka bir dosya kullanmak için PLANSTASH_DB ortam değişkenini ayarla.",
        ShowInFiles = "Klasörde göster",
        Remove = "Kaldır",
        RemoveTitle = "Klasör kaldırılsın mı?",
        RemoveBody = "Bu klasördeki dosya planları, durum geçmişleriyle birlikte listeden silinir. Diskteki dosyalara dokunulmaz.",
        ScanRules = "Tarama kuralları",
        ScanRulesFiles = "Plan klasörlerindeki veya adında “plan” geçen Markdown dosyaları alınır. README.md ve AGENTS.md alınmaz.",
        ScanRulesSkipped = "Atlanan klasörler: .git, node_modules, .venv, bin, obj, dist, build",
        ScanRulesReadOnly = "Taranan klasörlere hiçbir şey yazılmaz.",
        AgentTools = "Ajanın kullanabildiği araçlar",
        Open = "Açık",
        InProgress = "Devam ediyor",
        Closed = "Kapandı",
        Cancelled = "Vazgeçildi",
        Unknown = "Durumu belirsiz",
        NoRepository = "Repo yok",
        AppRecord = "Uygulama kaydı",
        FileMissing = "Dosya bulunamadı",
        SourceUnavailable = "Kaynağa erişilemiyor",
        FileUnreadable = "Dosya okunamıyor.",
        You = "Sen",
        File = "Dosya",
        NoFileToOpen = "Bu planın açılabilecek bir dosyası yok.",
        ChangedMeanwhile = "Plan bu arada değişti; güncel hâli gösteriliyor.",
        PlansShown = n => $"{n} plan gösteriliyor",
        FileStatusIs = status => $"Dosyadaki durum: {status}",
        LastScan = time => $"Son tarama {time}",
        Warnings = (n, first) => $"{n} uyarı: {first}",
        Created = id => $"{id} oluşturuldu",
        ManyMarked = (n, status) => $"{n} plan: {status}",
        Added = (who, status) => $"{who} ekledi ({status})",
        ClosedBy = who => $"{who} kapattı",
        CancelledBy = who => $"{who} vazgeçti",
        Reopened = (who, status) => $"{who} yeniden açtı ({status})",
        Changed = (who, from, to) => $"{who} durumu değiştirdi ({from} → {to})",
        Read = who => $"{who} okudu",
    };

    public static readonly Strings English = new()
    {
        Code = "en",
        Name = "English",
        Culture = CultureInfo.GetCultureInfo("en-US"),
        AddFolder = "Add folder…",
        ScanNow = "Scan now",
        NewPlan = "New plan…",
        AllRepositories = "All repositories",
        SearchHint = "Search title, repository or path",
        MissingFiles = "Missing files",
        NoteHint = "Note (optional)",
        OpenInEditor = "Open in editor",
        SaveAsMarkdown = "Save as Markdown…",
        UseFileStatus = "Use the file's status",
        StatusHistory = "Status history",
        AgentAccesses = "Agent access",
        MarkOpen = "Mark selected as Open",
        MarkClosed = "Mark selected as Closed",
        ChooseFolder = "Choose the folder that holds your repositories",
        Title = "Title",
        Save = "Save",
        ShowWindow = "Show Planstash",
        Quit = "Quit",
        AllPlans = "All plans",
        StatusLabel = "Status",
        Repositories = "Repositories",
        Export = "Export…",
        Cancel = "Cancel",
        Repository = "Repository",
        MarkdownPlan = "Plan (Markdown)",
        StoredInApp = "Saved in Planstash; nothing is written to the repository.",
        SelectPlan = "Select a plan to read it.",
        NoMatches = "No plan matches this filter.",
        EmptyTitle = "Collect your plans in one list",
        EmptyBody = "Choose the folder that holds your repositories. Planstash finds the Markdown plans in it and never writes into a scanned folder.",
        ConnectAgent = "Connect an agent (optional)",
        ConnectAgentBody = "Claude and Codex can read and update your plans through the local MCP server.",
        CopyConfig = "Copy configuration",
        Settings = "Settings",
        General = "General",
        Folders = "Folders",
        Agents = "Agents",
        Appearance = "Appearance",
        SystemTheme = "System",
        LightTheme = "Light",
        DarkTheme = "Dark",
        LanguageLabel = "Language",
        AutoScan = "Automatic scanning",
        AutoScanBody = "Watch the folders for changes and rescan when the window comes forward.",
        Database = "Catalog database",
        DatabaseHint = "Set the PLANSTASH_DB environment variable to use another file.",
        ShowInFiles = "Show in folder",
        Remove = "Remove",
        RemoveTitle = "Remove this folder?",
        RemoveBody = "This folder's file plans leave the list together with their status history. Files on disk are not touched.",
        ScanRules = "Scan rules",
        ScanRulesFiles = "Markdown files in plan folders, or with “plan” in their name, are included. README.md and AGENTS.md are not.",
        ScanRulesSkipped = "Skipped folders: .git, node_modules, .venv, bin, obj, dist, build",
        ScanRulesReadOnly = "Nothing is written into a scanned folder.",
        AgentTools = "Tools the agent can use",
        Open = "Open",
        InProgress = "In progress",
        Closed = "Closed",
        Cancelled = "Cancelled",
        Unknown = "Unknown",
        NoRepository = "No repository",
        AppRecord = "Saved in Planstash",
        FileMissing = "File not found",
        SourceUnavailable = "Source unavailable",
        FileUnreadable = "The file cannot be read.",
        You = "You",
        File = "File",
        NoFileToOpen = "This plan has no file that can be opened.",
        ChangedMeanwhile = "The plan changed in the meantime; showing the current version.",
        PlansShown = n => n == 1 ? "1 plan shown" : $"{n} plans shown",
        FileStatusIs = status => $"Status in file: {status}",
        LastScan = time => $"Last scan {time}",
        Warnings = (n, first) => $"{n} warning(s): {first}",
        Created = id => $"{id} created",
        ManyMarked = (n, status) => $"{n} plan(s): {status}",
        Added = (who, status) => $"{who} added it ({status})",
        ClosedBy = who => $"{who} closed it",
        CancelledBy = who => $"{who} cancelled it",
        Reopened = (who, status) => $"{who} reopened it ({status})",
        Changed = (who, from, to) => $"{who} changed the status ({from} → {to})",
        Read = who => $"{who} read it",
    };

    public static IReadOnlyList<Strings> All { get; } = [Turkish, English];

    /// <summary>The saved choice, else the system language, else English.</summary>
    public static Strings For(string? code) =>
        All.FirstOrDefault(s => s.Code == (code ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName)) ?? English;
}
