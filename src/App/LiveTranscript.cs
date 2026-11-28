namespace GeminiMenu;

/// <summary>One top-level chunk that finished (its text already has absolute timestamps).</summary>
public sealed record LiveChunk(int Index, int Total, TimeSpan Start, TimeSpan End, string Text, string? Model, bool IsGap);

/// <summary>Receives progress from <see cref="Jobs"/>. A sink must never throw into the job.</summary>
public interface ILiveSink
{
    /// <summary>The chunk plan is known: this many top-level chunks will be reported (on resume: only the remaining ones).</summary>
    void Begin(int totalChunks);
    void ChunkDone(LiveChunk chunk);

    /// <summary>The edited text so far (book style on a long recording is edited piece by piece). Optional.</summary>
    void EditProgress(string editedSoFar) { }
}

/// <summary>Fans out to several sinks; one failing sink never affects the others or the job.</summary>
public sealed class CompositeSink : ILiveSink
{
    readonly ILiveSink[] _sinks;
    public CompositeSink(params ILiveSink?[] sinks) => _sinks = sinks.Where(s => s != null).Select(s => s!).ToArray();

    public void Begin(int totalChunks) { foreach (var s in _sinks) Safe(() => s.Begin(totalChunks)); }
    public void ChunkDone(LiveChunk chunk) { foreach (var s in _sinks) Safe(() => s.ChunkDone(chunk)); }
    public void EditProgress(string editedSoFar) { foreach (var s in _sinks) Safe(() => s.EditProgress(editedSoFar)); }

    static void Safe(Action a) { try { a(); } catch (Exception e) { Log.Write("sink failed: " + e.Message); } }
}

public enum LivePhase { Transcribing, Processing, Done, Error, Cancelled }

public sealed record LiveSnapshot(long Seq, LivePhase Phase, string Title, string Html, string Plain, string Pending, string? Note, string? Saved,
    string? ExactHtml = null, string? ExactPlain = null, bool CanRegen = false, string Style = "auto", string StyleLabel = "");

/// <summary>
/// What the live page shows. Chunks may finish in any order (parallel mode) but the text only grows by the
/// contiguous finished prefix, merged with exactly the function the final result uses, so nothing jumps around.
/// </summary>
public sealed class LiveTranscript : ILiveSink
{
    readonly object _gate = new();
    LiveChunk?[] _slots = Array.Empty<LiveChunk?>();
    int _prefix, _done;
    string _merged = "";
    long _seq;
    LivePhase _phase = LivePhase.Transcribing;
    string _title;
    string _status = "";
    string? _note, _saved, _finalHtml, _finalPlain;
    string? _htmlCache; long _htmlCacheSeq = -1;

    // Book style: the exact transcript (first tab) stays as it is, the edit (second tab) grows piece by piece.
    string? _exact, _exactHtmlCache, _exactHtmlCacheFor;
    string? _edited, _regenError;
    bool _canRegen;
    EditStyle _styleChoice = EditStyle.Auto, _styleUsed = EditStyle.Auto, _pendingStyle = EditStyle.Auto;
    (string Title, string Html, string Plain, string? Note, string? Saved)? _prev;
    readonly SemaphoreSlim _regenSignal = new(0);

    public LiveTranscript(string title = "תמלול הקלטה") => _title = title;

    public long Seq { get { lock (_gate) return _seq; } }
    public bool IsFinished { get { lock (_gate) return _phase is LivePhase.Done or LivePhase.Error or LivePhase.Cancelled; } }

    /// <summary>Text that was transcribed in an earlier run (resume): shown first, new chunks continue after it.</summary>
    public void Seed(string text)
    {
        lock (_gate) { _merged = text ?? ""; _seq++; }
    }

    public void Begin(int totalChunks)
    {
        lock (_gate)
        {
            _slots = new LiveChunk?[Math.Max(0, totalChunks)];
            _prefix = 0; _done = 0;
            _seq++;
        }
    }

    public void ChunkDone(LiveChunk c)
    {
        lock (_gate)
        {
            if (c.Index < 0 || c.Index >= _slots.Length || _slots[c.Index] != null) return;
            _slots[c.Index] = c;
            _done++;
            while (_prefix < _slots.Length && _slots[_prefix] is { } next)
            {
                _merged = Jobs.MergeChunkTranscripts(_merged, next.Text);
                _prefix++;
            }
            _seq++;
        }
    }

    /// <summary>The exact transcript is complete and a book-style edit starts: from now on the page shows two tabs.</summary>
    public void BeginEditing(string exactTranscript)
    {
        lock (_gate)
        {
            _exact = exactTranscript ?? "";
            _edited = "";
            _phase = LivePhase.Processing; _status = "מסגנן את הטקסט לספר...";
            _seq++;
        }
    }

    public void EditProgress(string editedSoFar)
    {
        lock (_gate)
        {
            if (_exact == null) return;
            _edited = editedSoFar ?? "";
            _seq++;
        }
    }

    /// <summary>The user asked (in the page) to create the edit again, optionally in another style. False when not possible right now.</summary>
    public bool RequestRegen(EditStyle style)
    {
        lock (_gate)
        {
            if (!_canRegen || _phase != LivePhase.Done || _finalHtml == null) return false;
            _prev = (_title, _finalHtml, _finalPlain ?? "", _note, _saved);
            _styleChoice = style; _pendingStyle = style;
            _regenError = null; _edited = "";
            _phase = LivePhase.Processing; _status = "יוצר מחדש את הנוסח הכתוב...";
            _finalHtml = null; _finalPlain = null;
            _seq++;
        }
        _regenSignal.Release();
        return true;
    }

    /// <summary>Waits for a regenerate request; null when none came in the given time.</summary>
    public async Task<EditStyle?> WaitRegenAsync(TimeSpan timeout, CancellationToken ct)
    {
        if (!await _regenSignal.WaitAsync(timeout, ct).ConfigureAwait(false)) return null;
        lock (_gate) return _pendingStyle;
    }

    /// <summary>The new edit failed: the previous one comes back, with the reason shown under it.</summary>
    public void RegenFailed(string message)
    {
        lock (_gate)
        {
            if (_prev is { } p)
            {
                _title = p.Title; _finalHtml = p.Html; _finalPlain = p.Plain; _note = p.Note; _saved = p.Saved;
            }
            _phase = LivePhase.Done; _regenError = message; _edited = null; _seq++;
        }
    }

    /// <summary>The raw transcript is complete and is now being edited / summarized / saved.</summary>
    public void Processing(string status)
    {
        lock (_gate) { _phase = LivePhase.Processing; _status = status; _seq++; }
    }

    public void Complete(string title, string bodyHtml, string plain, string? note, string? savedPath,
        string? exactPlain = null, bool canRegen = false, EditStyle? styleUsed = null)
    {
        lock (_gate)
        {
            _phase = LivePhase.Done; _title = title; _finalHtml = bodyHtml; _finalPlain = plain; _note = note; _saved = savedPath;
            if (exactPlain != null) _exact = exactPlain;
            _canRegen = canRegen && _exact != null;
            if (styleUsed != null) _styleUsed = styleUsed.Value;
            _edited = null; _regenError = null; _seq++;
        }
    }

    public void Fail(string message)
    {
        lock (_gate) { _phase = LivePhase.Error; _status = message; _seq++; }
    }

    public void Cancel()
    {
        lock (_gate) { _phase = LivePhase.Cancelled; _seq++; }
    }

    public LiveSnapshot Snapshot()
    {
        lock (_gate)
        {
            string html, plain;
            if (_phase == LivePhase.Done && _finalHtml != null) { html = _finalHtml; plain = _finalPlain ?? ""; }
            else if (_exact != null)
            {
                // Two-tab mode: the main area holds the edit so far, the exact transcript has its own tab.
                var edited = _edited ?? "";
                if (_htmlCacheSeq != _seq) { _htmlCache = edited.Length == 0 ? "" : HtmlPages.BookBody(edited); _htmlCacheSeq = _seq; }
                html = _htmlCache ?? "";
                plain = edited;
            }
            else
            {
                if (_htmlCacheSeq != _seq) { _htmlCache = HtmlPages.TranscriptBody(_merged); _htmlCacheSeq = _seq; }
                html = _htmlCache ?? "";
                plain = _merged;
            }

            string pending = _phase switch
            {
                LivePhase.Transcribing => _slots.Length == 0
                    ? "מתמלל..."
                    : $"מתמלל... (הושלמו {_done} מתוך {_slots.Length} קטעים)",
                LivePhase.Processing => string.IsNullOrWhiteSpace(_status) ? "מעבד את התמלול..." : _status,
                LivePhase.Done when _regenError != null => _regenError,
                LivePhase.Error => "התמלול נכשל: " + _status + " מה שתומלל עד כה נשמר.",
                LivePhase.Cancelled => "התמלול בוטל. מה שתומלל עד כה נשמר.",
                _ => "",
            };
            string? exactHtml = null;
            if (_exact != null)
            {
                if (!ReferenceEquals(_exactHtmlCacheFor, _exact)) { _exactHtmlCache = HtmlPages.TranscriptBody(_exact); _exactHtmlCacheFor = _exact; }
                exactHtml = _exactHtmlCache;
            }
            return new LiveSnapshot(_seq, _phase, _title, html, plain, pending, _note, _saved,
                exactHtml, _exact, _canRegen, _styleChoice.ToString().ToLowerInvariant(),
                _canRegen ? (_styleChoice == EditStyle.Auto ? "זוהה: " + BookStyle.StyleName(_styleUsed) : "") : "");
        }
    }
}
