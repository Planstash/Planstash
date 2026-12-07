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
    public required string ChooseStatus { get; init; }
    public required string NoteHint { get; init; }
    public required string Apply { get; init; }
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
        ChooseStatus = "Durum seç",
        NoteHint = "Not (isteğe bağlı)",
        Apply = "Uygula",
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
        ChooseStatus = "Choose status",
        NoteHint = "Note (optional)",
        Apply = "Apply",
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
