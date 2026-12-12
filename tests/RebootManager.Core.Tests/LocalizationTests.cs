using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RebootManager.Core.Localization;
using RebootManager.Core.Policy;
using RebootManager.Core.Templating;
using Xunit;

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

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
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

    private static string[] Placeholders(string s) => [.. PlaceholderRegex().Matches(s).Select(m => m.Value).Order(StringComparer.Ordinal)];

    [GeneratedRegex(@"\{[A-Za-z0-9]+(:[^}]*)?\}")]
    private static partial Regex PlaceholderRegex();
}
