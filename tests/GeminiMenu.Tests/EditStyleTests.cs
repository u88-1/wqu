
using Xunit;

namespace GeminiMenu;

public class EditStyleTests
{
    [Fact]
    public void Auto_OneSpeaker_ResolvesToProse()
    {
        var src = "[00:00:01] דובר 1: שלום\n[00:00:05] דובר 1: להתראות";
        Assert.Equal(EditStyle.Prose, BookStyle.Resolve(EditStyle.Auto, src));
    }

    [Fact]
    public void Auto_TwoSpeakers_ResolvesToDialogue()
    {
        var src = "דובר 1: שלום\nדובר 2: שלום לך";
        Assert.Equal(EditStyle.Dialogue, BookStyle.Resolve(EditStyle.Auto, src));
    }

    [Fact]
    public void ManualChoice_IsKept()
    {
        Assert.Equal(EditStyle.Prose, BookStyle.Resolve(EditStyle.Prose, "דובר 1: א\nדובר 2: ב"));
        Assert.Equal(EditStyle.Dialogue, BookStyle.Resolve(EditStyle.Dialogue, "דובר 1: א"));
    }

    [Fact]
    public void BuildPrompt_StyleRule_IsAddedOnlyForManualOrResolvedStyles()
    {
        Assert.Contains("פרוזה רציפה", BookStyle.BuildPrompt(1, 1, "", EditStyle.Prose));
        Assert.Contains("שמור על החלוקה לדוברים", BookStyle.BuildPrompt(1, 1, "", EditStyle.Dialogue));
        Assert.DoesNotContain("סגנון הפלט (נבחר", BookStyle.BuildPrompt(1, 1, ""));
    }

    [Fact]
    public void ParseStyle_UnknownIsAuto()
    {
        Assert.Equal(EditStyle.Auto, BookStyle.ParseStyle(null));
        Assert.Equal(EditStyle.Auto, BookStyle.ParseStyle("x"));
        Assert.Equal(EditStyle.Prose, BookStyle.ParseStyle("PROSE"));
        Assert.Equal(EditStyle.Dialogue, BookStyle.ParseStyle("dialogue"));
    }

    [Fact]
    public void ResultPage_WithExactTranscript_HasTwoTabsExactFirst_AndLiteraryJustifiedCss()
    {
        var r = new JobResult(JobKind.Transcribe, "a.mp3", "<p>נוסח כתוב</p>", "נוסח כתוב", null, Title: "טקסט בסגנון ספר",
            ExactBodyHtml: "<p>תמלול מדויק כאן</p>", ExactPlainText: "תמלול מדויק כאן");
        var html = HtmlPages.ResultPage(r);
        Assert.True(html.IndexOf("id=\"tab-exact\"") < html.IndexOf("id=\"tab-book\""));
        Assert.Contains("תמלול מדויק כאן", html);
        Assert.Contains("text-align:justify", html);
        Assert.Contains("serif", html);
    }

    [Fact]
    public void ResultPage_WithoutExactTranscript_HasNoTabs()
    {
        var r = new JobResult(JobKind.Transcribe, "a.mp3", "<p>x</p>", "x", null);
        Assert.DoesNotContain("id=\"tab-exact\"", HtmlPages.ResultPage(r));
    }

    [Fact]
    public async Task EditedText_UsesResolvedStyleInPrompt_AndReportsProgress()
    {
        var prompts = new List<string>();
        var progress = new List<string>();
        Jobs.Generate gen = (parts, cfg, ct) =>
        {
            prompts.Add((string)parts[0]!["text"]!);
            return Task.FromResult(new GenResult("טקסט ערוך", "STOP"));
        };
        await Jobs.BookStyleTextAsync("דובר 1: שלום", gen, _ => { }, CancellationToken.None, EditStyle.Auto, progress.Add);
        Assert.Contains("פרוזה רציפה", prompts[0]);
        Assert.Single(progress);
    }

    [Fact]
    public void LiveTranscript_RegenOnlyWhenDoneAndAllowed_AndFailureRestoresPrevious()
    {
        var live = new LiveTranscript();
        Assert.False(live.RequestRegen(EditStyle.Prose));
        live.BeginEditing("תמלול");
        live.Complete("כותרת", "<p>ערוך</p>", "ערוך", null, null, "תמלול", true, EditStyle.Prose);
        Assert.True(live.RequestRegen(EditStyle.Dialogue));
        Assert.Equal(LivePhase.Processing, live.Snapshot().Phase);
        live.RegenFailed("נכשל");
        var s = live.Snapshot();
        Assert.Equal(LivePhase.Done, s.Phase);
        Assert.Equal("<p>ערוך</p>", s.Html);
        Assert.Equal("נכשל", s.Pending);
        Assert.Contains("תמלול", s.ExactHtml);
    }
}
