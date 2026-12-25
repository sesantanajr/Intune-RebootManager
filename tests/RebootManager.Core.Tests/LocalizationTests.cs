using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using RebootManager.Core.Localization;
using RebootManager.Core.Policy;
using RebootManager.Core.Templating;

namespace RebootManager.Core.Tests;

public sealed partial class LocalizationTests
{
    [Fact]
    public void EveryKeyHasBothLanguagesWithTheSamePlaceholders()
    {
        foreach (var key in UiText.Keys)
        {
            var en = UiText.Get(key, UiText.English);
            var pt = UiText.Get(key, UiText.Portuguese);
            Assert.False(string.IsNullOrWhiteSpace(en), key);
            Assert.False(string.IsNullOrWhiteSpace(pt), key);
            Assert.Equal(Placeholders(en), Placeholders(pt));
            Assert.Empty(MessageTemplate.UnknownVariables(en));
            Assert.Empty(MessageTemplate.UnknownVariables(pt));
        }
    }

    [Theory]
    [InlineData("Auto", "pt-BR", "pt-BR")]
    [InlineData("Auto", "pt-PT", "pt-BR")]
    [InlineData("Auto", "de-DE", "en-US")]
    [InlineData("EnUs", "pt-BR", "en-US")]
    [InlineData("PtBr", "en-US", "pt-BR")]
    public void LanguageResolution(string policy, string culture, string expected) =>
        Assert.Equal(expected, UiText.ResolveLanguage(policy, CultureInfo.GetCultureInfo(culture)));

    [Fact]
    public void Durations()
    {
        Assert.Equal("2 d 4 h", UiText.Duration(TimeSpan.FromHours(52), UiText.English));
        Assert.Equal("3 h 05 min", UiText.Duration(TimeSpan.FromMinutes(185), UiText.English));
        Assert.Equal("12 min", UiText.Duration(TimeSpan.FromMinutes(11.2), UiText.English));
        Assert.Equal("4:09", UiText.Duration(TimeSpan.FromSeconds(249), UiText.English, countdown: true));
        Assert.Equal("0 min", UiText.Duration(TimeSpan.FromMinutes(-5), UiText.English));
        Assert.Equal("4 horas", UiText.SnoozeOption(240, UiText.Portuguese));
        Assert.Equal("1 hour", UiText.SnoozeOption(60, UiText.English));
        Assert.Equal("30 minutes", UiText.SnoozeOption(30, UiText.English));
    }

    [Fact]
    public void ReferenceProfileExamplesAreValidPolicies()
    {
        var dir = Path.Combine(RepoRoot(), "examples", "Policies");
        var files = Directory.GetFiles(dir, "*.json");
        Assert.Equal(7, files.Length);
        foreach (var file in files)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var values = new Dictionary<string, object>();
            foreach (var p in doc.RootElement.GetProperty("values").EnumerateObject())
            {
                values[p.Name] = p.Value.ValueKind == JsonValueKind.Number ? p.Value.GetInt32() : p.Value.GetString()!;
            }

            var result = PolicyLoader.Load(values);
            Assert.True(result.IsValid, $"{Path.GetFileName(file)}: {string.Join("; ", result.Issues)}");
            Assert.Equal(values.Count, result.Configured.Count);
        }
    }

    [Theory]
    [InlineData("en-US", "Example: ")]
    [InlineData("pt-BR", "Exemplo: ")]
    public void Examples_in_the_help_texts_are_valid_policies(string language, string label)
    {
        var help = XDocument.Load(Path.Combine(RepoRoot(), "policies", language, "Intune-RebootManager.adml"));
        var examples = help.Descendants().Where(e => e.Name.LocalName == "string").SelectMany(e => e.Value.Split('\n')).Where(l => l.StartsWith(label, StringComparison.Ordinal)).ToList();
        Assert.Equal(102, examples.Count);
        foreach (var example in examples)
        {
            var values = new Dictionary<string, object>();
            foreach (var pair in Regex.Split(example.Trim().Substring(label.Length), @"; (?=\w+=)"))
            {
                var name = pair.Substring(0, pair.IndexOf('='));
                var text = pair.Substring(name.Length + 1).Trim('"'); // texts are between quotes, as in a .reg file
                values[name] = PolicyCatalog.Values.Single(v => v.ValueName == name).Kind == PolicyValueKind.Text ? text : int.Parse(text, CultureInfo.InvariantCulture);
            }

            var result = PolicyLoader.Load(values);
            Assert.True(result.IsValid && !result.Issues.Any(i => values.ContainsKey(i.ValueName)), $"{example}: {string.Join("; ", result.Issues)}");
        }
    }

    /// <summary>From the location of this source file, so the tests can be built into any folder.</summary>
    private static string RepoRoot([System.Runtime.CompilerServices.CallerFilePath] string source = "")
    {
        var dir = new FileInfo(source).Directory;
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }

    [Theory]
    [InlineData("Exception:Meeting,OnBattery", "en-US", "meeting in progress; running on battery")]
    [InlineData("Exception:CriticalApplication:cad.exe", "pt-BR", "aplicativo crítico em execução: cad.exe")]
    [InlineData("MaintenanceWindow", "pt-BR", "aguardando a janela de manutenção")]
    [InlineData("SomethingNew", "en-US", "SomethingNew")]
    public void Deferral_codes_are_shown_as_text(string code, string language, string expected) =>
        Assert.Equal(expected, UiText.DeferralReason(code, language));

    private static string[] Placeholders(string s) => [.. PlaceholderPattern.Matches(s).Cast<Match>().Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal)];

    private static readonly Regex PlaceholderPattern = new(@"\{[A-Za-z0-9]+(:[^}]*)?\}", RegexOptions.CultureInvariant);
}
