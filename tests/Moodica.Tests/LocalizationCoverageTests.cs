using System.Text.Json;
using System.Text.RegularExpressions;
using Moodica.Services.Localization;

namespace Moodica.Tests;

/// <summary>
/// İngilizce desteği (DECISION-49): görünümlerde ve kodda çeviriye verilen her Türkçe metnin Resources/en.json'da karşılığı
/// olmalı; yoksa İngilizce sayfada Türkçe görünür. Ayrıca karşılıklardaki {0} yer tutucuları Türkçesiyle aynı olmalı.
/// </summary>
public partial class LocalizationCoverageTests
{
    private static readonly string AppDirectory = FindAppDirectory();

    private static readonly Dictionary<string, string> English =
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(AppDirectory, "Resources", "en.json")))!;

    [GeneratedRegex("""(?:(?:\bL)\[|\bL\.GetString\(|SiteText\.(?:T|Key)\()\s*"((?:[^"\\]|\\.)*)"(?=\s*[\],)])""")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("""ViewData\["Title"\]\s*=\s*"((?:[^"\\]|\\.)*)"\s*;""")]
    private static partial Regex TitlePattern();

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    public static TheoryData<string> SourceFiles()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(AppDirectory, "*.*", SearchOption.AllDirectories)
                     .Where(f => f.EndsWith(".cshtml") || f.EndsWith(".cs"))
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                                 !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                     .Order())
        {
            data.Add(Path.GetRelativePath(AppDirectory, file));
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(SourceFiles))]
    public void EveryTranslatedText_HasAnEnglishVersion(string file)
    {
        // Yorum satırlarındaki örnekler sayılmaz.
        var source = string.Join(Environment.NewLine, File.ReadAllLines(Path.Combine(AppDirectory, file))
            .Where(line => !line.TrimStart().StartsWith("//") && !line.TrimStart().StartsWith("///")));
        var keys = KeyPattern().Matches(source).Select(m => Unescape(m.Groups[1].Value)).ToList();
        // Çeviriye geçmiş görünümlerde sayfa başlığı da çevrilir.
        if (file.EndsWith(".cshtml") && keys.Count > 0)
        {
            keys.AddRange(TitlePattern().Matches(source).Select(m => Unescape(m.Groups[1].Value)));
        }

        var missing = keys.Distinct().Where(k => !English.ContainsKey(k)).ToList();
        Assert.True(missing.Count == 0, "en.json'da karşılığı olmayan metinler: " + string.Join(" | ", missing));
    }

    /// <summary>
    /// Çeviriden geçmeyen metin: öznitelikte, etiket arasında ya da betik dizesinde Türkçe harf. İngilizce sayfada 10 yerde böyle Türkçe
    /// kalmıştı (23 Aralık). Uzun hukuki metinler ve yazılar ayrı görünümdedir; konsol iletileri kullanıcıya görünmez.
    /// </summary>
    [Theory]
    [MemberData(nameof(ViewFiles))]
    public void Views_HaveNoTurkishTextOutsideTranslation(string file)
    {
        var source = RazorComment().Replace(File.ReadAllText(Path.Combine(AppDirectory, file)), string.Empty);
        source = ScriptComment().Replace(source, string.Empty);
        source = KeyPattern().Replace(source, string.Empty);
        var raw = RawAttribute().Matches(source).Concat(RawText().Matches(source)).Concat(RawScriptText().Matches(source)).Concat(RawMapping().Matches(source))
            .Select(m => m.Value.Trim())
            .Where(t => !AllowedRawTexts.Any(t.Contains))
            .ToList();

        Assert.True(raw.Count == 0, "çeviriden geçmeyen metinler: " + string.Join(" | ", raw));
    }

    /// <summary>
    /// Sunucunun ekrana verdiği cümleler de çeviriden geçmeli ("Randevu zaten bu durumda." İngilizcede Türkçe kalmıştı). Günlük, istisna,
    /// form doğrulaması (FormModelMessages_HaveAnEnglishVersion) ve gösterilirken çevrilen sabitler ayrıdır.
    /// </summary>
    [Theory]
    [MemberData(nameof(ServerFiles))]
    public void ServerMessages_AreTranslated(string file)
    {
        var raw = File.ReadAllLines(Path.Combine(AppDirectory, file))
            .Select(line => line.Trim())
            .Where(line => !line.StartsWith("//") && !NotOnScreen().IsMatch(line) && Sentence().IsMatch(line))
            .ToList();

        Assert.True(raw.Count == 0, "çeviriden geçmeyen cümleler: " + string.Join(" | ", raw));
    }

    public static TheoryData<string> ServerFiles() => new(new[] { "Controllers", "Hubs", "Services", "ViewModels", "Models" }
        .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(AppDirectory, folder), "*.cs", SearchOption.AllDirectories))
        .Select(f => Path.GetRelativePath(AppDirectory, f))
        // Kendi metinlerini kendi yolundan çeviren ya da yalnızca Türkçe yazan dosyalar: kitap ve model metinleri, kişisel veri dökümü,
        // ödeme kuruluşuna giden metinler, ülke ve hata adları.
        .Where(f => !OwnTexts().IsMatch(f.Replace('\\', '/')))
        .Order());

    [GeneratedRegex(@"Evidence/|Matching/|Catalog\.cs|PersonalDataExport|Iyzico|PhoneNumberRules|TurkishIdentityErrorDescriber|DataProtectionSetup")]
    private static partial Regex OwnTexts();

    [GeneratedRegex(@"SiteText\.|\bconst string\b|[Ll]og(?:ger|Warning|Error|Information)|throw new|Exception\(|ErrorMessage|\.Validate\(|LastError|_auditLog|var description =|\{PaymentId\}")]
    private static partial Regex NotOnScreen();

    [GeneratedRegex(@"""[A-ZÇŞİÖÜĞ][a-zçğıöşü]+ [^""]{8,}[.!?]""")]
    private static partial Regex Sentence();

    /// <summary>Dil adı kendi dilinde yazılır; randevu durumu betikten sunucuya giden değerdir, görünmez.</summary>
    private static readonly string[] AllowedRawTexts = ["Türkçe", "data-new-status"];

    public static TheoryData<string> ViewFiles() => new(Directory.EnumerateFiles(Path.Combine(AppDirectory, "Views"), "*.cshtml", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(AppDirectory, f))
        .Where(f => !LongText().IsMatch(f.Replace('\\', '/')))
        .Order());

    [GeneratedRegex(@"Views/(?:Gizlilik/_.*Metni|KendineYardim/Icerik/|.*\.en\.cshtml)")]
    private static partial Regex LongText();

    [GeneratedRegex(@"@\*.*?\*@|<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex RazorComment();

    [GeneratedRegex(@"(?<![:""'])//.*$|console\.\w+\(.*$", RegexOptions.Multiline)]
    private static partial Regex ScriptComment();

    [GeneratedRegex(@"\b(?:aria-label|title|placeholder|alt)=""[^""]*[ğışçöüĞİŞÇÖÜ][^""]*""")]
    private static partial Regex RawAttribute();

    /// <summary>Çevrilmeden basılan eşleme: AppointmentStatus.Approved => "Onaylandı". Çevrilerek basılanlar SiteText.Key ile yazılır.</summary>
    [GeneratedRegex(@"=> ""[^""]*[ğışçöüĞİŞÇÖÜ][^""]*""")]
    private static partial Regex RawMapping();

    [GeneratedRegex(">[^<>@{};=]*[ğışçöüĞİŞÇÖÜ][^<>@{};=]*<")]
    private static partial Regex RawText();

    [GeneratedRegex("'[^'<>\\n]*[ğışçöüĞİŞÇÖÜ][^'<>\\n]*'")]
    private static partial Regex RawScriptText();

    [Fact]
    public void EnglishTexts_KeepTheSamePlaceholders()
    {
        var mismatched = English
            .Where(pair => !Placeholder().Matches(pair.Key).Select(m => m.Value).Order()
                .SequenceEqual(Placeholder().Matches(pair.Value).Select(m => m.Value).Order()))
            .Select(pair => pair.Key)
            .ToList();

        Assert.True(mismatched.Count == 0, "Yer tutucuları uyuşmayan çeviriler: " + string.Join(" | ", mismatched));
    }

    [Fact]
    public void FormModelMessages_HaveAnEnglishVersion()
    {
        // Doğrulama mesajları ve alan adları AddDataAnnotationsLocalization ile sözlükten çevrilir.
        var texts = typeof(SiteText).Assembly.GetTypes()
            .SelectMany(t => t.GetProperties())
            .SelectMany(p => p.GetCustomAttributes(inherit: true))
            .SelectMany(a => a switch
            {
                System.ComponentModel.DataAnnotations.ValidationAttribute v when v.ErrorMessage != null => [v.ErrorMessage],
                System.ComponentModel.DataAnnotations.DisplayAttribute d when d.Name != null => [d.Name],
                _ => Array.Empty<string>()
            })
            .Distinct();

        var missing = texts.Where(t => !English.ContainsKey(t)).ToList();
        Assert.True(missing.Count == 0, "en.json'da karşılığı olmayan form metinleri: " + string.Join(" | ", missing));
    }

    [Theory]
    [InlineData("Views/Gizlilik", "_*Metni.cshtml")]
    [InlineData("Views/KendineYardim/Icerik", "_*.cshtml")]
    public void LongTexts_HaveAnEnglishView(string folder, string pattern)
    {
        // Hukuki metinler ve kendine yardım yazıları çeviri sözlüğünde değil, _X.en.cshtml görünümünde (I-9).
        var turkish = Directory.GetFiles(Path.Combine(AppDirectory, folder), pattern)
            .Where(f => !f.EndsWith(".en.cshtml"))
            .ToList();

        Assert.NotEmpty(turkish);
        var missing = turkish.Where(f => !File.Exists(f[..^".cshtml".Length] + ".en.cshtml")).Select(Path.GetFileName).ToList();
        Assert.True(missing.Count == 0, "İngilizce görünümü olmayan metinler: " + string.Join(" | ", missing));
    }

    [Fact]
    public void StoredCancellationReasons_HaveAnEnglishVersion()
    {
        // Sistemin yazdığı iptal gerekçeleri Türkçe saklanır, danışan panelinde SiteText.T ile çevrilir.
        string[] reasons =
        [
            Moodica.Services.AppointmentStatusService.SystemCancellationReason,
            Moodica.Services.AppointmentStatusService.HealthConsentWithdrawnReason,
            Moodica.Services.DoctorScheduleService.LeaveCancellationReason,
            Moodica.Services.AccountDeletionService.PatientDeletedReason,
            Moodica.Services.Payments.PaymentService.HoldExpiredReason,
            Moodica.Services.Payments.PaymentService.AbandonedReason
        ];

        Assert.All(reasons, r => Assert.True(English.ContainsKey(r), "en.json'da yok: " + r));
    }

    [Fact]
    public void SiteText_ReturnsTurkishOutsideEnglishRequests()
    {
        using (SiteCultures.Use(SiteCultures.Turkish))
        {
            Assert.Equal("Uzmanlar", SiteText.T("Uzmanlar"));
        }
    }

    private static string Unescape(string key) => key.Replace("\\\"", "\"").Replace("\\\\", "\\");

    internal static string FindAppDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Moodica.sln")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("Moodica.sln bulunamadı."), "src", "Moodica.Web");
    }
}
