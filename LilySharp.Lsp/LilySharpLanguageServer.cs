// Lily# - Music notation compiler
// Copyright (C) 2025-2026 Yoshifumi Tsuda
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using LilySharp.Core.Editing;
using LilySharp.Lsp.Protocol;
using StreamJsonRpc;
using LilySharp.Core.Syntax;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Music;
using LspRange = LilySharp.Lsp.Protocol.Range;
using LspDiagnosticSeverity = LilySharp.Lsp.Protocol.DiagnosticSeverity;
using CoreDiagnosticSeverity = LilySharp.Core.Syntax.DiagnosticSeverity;
using CoreDiagnostic = LilySharp.Core.Syntax.Diagnostic;

namespace LilySharp.Lsp;

/// <summary>
/// LilySharp Language Server implementation.
/// </summary>
public sealed partial class LilySharpLanguageServer
{
    /// <summary>Reported to the client (lilysharp/version). Read from the
    /// assembly's informational version — the build stamps it with the package
    /// version and git SHA — so it can never go stale the way the previous
    /// hand-written constant did (it still said 0.1.1-20260702 in July 3
    /// builds, making every fresh deploy look like yesterday's server).</summary>
    public static readonly string Version =
        System.Attribute.GetCustomAttribute(
            typeof(LilySharpLanguageServer).Assembly,
            typeof(System.Reflection.AssemblyInformationalVersionAttribute))
            is System.Reflection.AssemblyInformationalVersionAttribute info
            ? info.InformationalVersion : "unknown";

    private readonly JsonRpc _rpc;

    /// <summary>Test hook (InternalsVisibleTo): the underlying connection. The
    /// async-dispatch nets wrap its CancellationStrategy to observe inbound
    /// cancellation deterministically — StreamJsonRpc applies $/cancelRequest to a
    /// request's CancellationTokenSource in the background, so nothing ON the
    /// protocol can fence "the cancel has taken effect".</summary>
    internal JsonRpc Rpc => _rpc;

    private readonly DocumentManager _documentManager = new();

    // Debounced diagnostics: typing bursts cancel the pending validation run
    // so only the settled document gets validated, not every keystroke.
    // didOpen/didSave still publish immediately.
    private const int DiagnosticsDebounceMs = 200;
    private readonly Dictionary<Uri, CancellationTokenSource> _pendingDiagnostics = [];
    private readonly object _diagnosticsGate = new();

    // Editor setting (lilysharp.editing.flatSpelling): when true the completer
    // suggests the contracted Dutch flats es/as instead of ees/aes. Compilation
    // accepts both regardless; this only changes suggestions. Seeded from the
    // client's initializationOptions at start and kept live via
    // DidChangeConfiguration. Default = full (ees/aes).
    private bool _flatSpellingContracted;

    // The client's UI language from `initialize` (LSP `locale`): the language the lessons
    // are offered in, falling back to English lesson by lesson (LessonsFor). Null = English.
    private string? _locale;

    /// <summary>
    /// True iff the pushed settings ask for the contracted Dutch flats (es/as).
    /// The client sends <c>{ completion: { flatSpelling: "contracted" | "full" } }</c>
    /// both as initializationOptions and in didChangeConfiguration, so one parse
    /// serves both entry points. null / missing / anything-but-"contracted" means
    /// the default, full (ees/aes).
    /// </summary>
    internal static bool ParseFlatSpellingContracted(Newtonsoft.Json.Linq.JObject? settings) =>
        settings?["completion"]?["flatSpelling"]?.ToString() == "contracted";

    /// <summary>
    /// Applies <c>lilysharp.fonts.folders</c> — <c>{ fonts: { paths: ["…", …] } }</c> in the pushed
    /// settings — as the music fonts' extra search folders (<c>MusicFonts.SetSearchDirectories</c>);
    /// settings without the key leave them as they are. The book names a font only; the folders
    /// say where this machine keeps it (2026-10-09).
    /// </summary>
    internal static bool ApplyFontPaths(Newtonsoft.Json.Linq.JObject? settings)
    {
        if (settings?["fonts"]?["paths"] is not Newtonsoft.Json.Linq.JArray paths)
            return false;
        return LilySharp.Core.Svg.Layout.MusicFonts.SetSearchDirectories(
            paths.Select(p => p.ToString()).Select(Environment.ExpandEnvironmentVariables));
    }

    /// <summary>
    /// Applies <c>lilysharp.library.folders</c> — <c>{ library: { folders: ["…", …] } }</c> — as the folders a
    /// <c>using</c> is looked for in after the one beside its file, before Documents\Lily#\Library
    /// (<see cref="LilySharp.Core.Parser.UsingExpander.LibraryFolders"/>, owner's decision 2026-12-01).
    /// Settings without the key leave them as they are; true when they changed.
    /// </summary>
    internal static bool ApplyLibraryFolders(Newtonsoft.Json.Linq.JObject? settings)
    {
        if (settings?["library"]?["folders"] is not Newtonsoft.Json.Linq.JArray folders)
            return false;
        var next = folders.Select(p => Environment.ExpandEnvironmentVariables(p.ToString().Trim())).Where(p => p.Length > 0)
            .Append(LilySharp.Core.Parser.UsingExpander.DefaultLibrary).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (next.SequenceEqual(LilySharp.Core.Parser.UsingExpander.LibraryFolders, StringComparer.OrdinalIgnoreCase))
            return false;
        LilySharp.Core.Parser.UsingExpander.LibraryFolders = next;
        return true;
    }

    public LilySharpLanguageServer(Stream input, Stream output)
    {
        var handler = new HeaderDelimitedMessageHandler(output, input);
        _rpc = new JsonRpc(handler);
        _rpc.AddLocalRpcTarget(this, new JsonRpcTargetOptions
        {
            UseSingleObjectParameterDeserialization = true
        });
    }

    public async Task RunAsync()
    {
        _rpc.StartListening();
        await _rpc.Completion;
    }

    // ========== Request dispatch ==========

    /// <summary>
    /// Runs a request handler on the thread pool so the RPC dispatch loop is free to
    /// read the next message. StreamJsonRpc dispatches incoming messages IN ORDER and
    /// does not process the next until the current handler returns or yields — with
    /// every handler synchronous, one slow preview render held every queued didChange,
    /// completion and diagnostics schedule behind it (2026-08-26 review, appendix F
    /// finding 1: the largest structural risk to keystroke latency). Every request
    /// that reads a document or computes goes through here; the NOTIFICATIONS
    /// (didOpen/didChange/didClose/didSave) deliberately stay synchronous — they
    /// mutate document state and their relative order is the protocol's consistency
    /// model. Requests only read immutable <see cref="Document"/> snapshots (each
    /// handler takes its snapshot once, at entry), so running them concurrently with
    /// the notification stream and each other is safe.
    /// </summary>
    /// <remarks>
    /// <paramref name="token"/> is StreamJsonRpc's own wiring of the client's
    /// $/cancelRequest (sent automatically by VS Code when e.g. a completion is
    /// superseded by more typing), so a request the editor no longer wants is dropped
    /// before its work starts instead of running to a thrown-away answer. The token is
    /// checked before the handler runs (<see cref="Task.Run{TResult}(Func{TResult}, CancellationToken)"/>),
    /// not during it — the handlers are short scans except the svg render, which has
    /// its own mid-flight check at the render gate (see <c>GetSvg</c>).
    /// </remarks>
    private static Task<T> OffDispatch<T>(Func<T> handler, CancellationToken token)
        => Task.Run(handler, token);

    [JsonRpcMethod(Methods.InitializeName, UseSingleObjectParameterDeserialization = true)]
    public InitializeResult Initialize(InitializeParams @params)
    {
        // completion.flatSpelling: "contracted" makes the completer suggest es/as
        // in flat keys instead of ees/aes (both always compile). This is the
        // STARTUP value; DidChangeConfiguration keeps it live afterwards.
        _flatSpellingContracted = ParseFlatSpellingContracted(
            @params.InitializationOptions as Newtonsoft.Json.Linq.JObject);
        ApplyFontPaths(@params.InitializationOptions as Newtonsoft.Json.Linq.JObject);
        ApplyLibraryFolders(@params.InitializationOptions as Newtonsoft.Json.Linq.JObject);
        _locale = @params.Locale;

        return new InitializeResult
        {
            Capabilities = new ServerCapabilities
            {
                PositionEncoding = "utf-16",
                TextDocumentSync = new TextDocumentSyncOptions
                {
                    OpenClose = true,
                    Change = TextDocumentSyncKind.Incremental,
                    Save = new SaveOptions { IncludeText = true }
                },
                CompletionProvider = new CompletionOptions
                {
                    // '.' only for the placement qualifier (`@todo("memo").` → up/down);
                    // Completion answers nothing else a '.' triggers.
                    // '`' only where a fenced text may begin (```md, owner's request
                    // 2026-11-13): Completion answers nothing else a backtick triggers.
                    TriggerCharacters = ["\\", "@", " ", ".", "!", FenceTrigger],
                    ResolveProvider = false
                },
                HoverProvider = true,
                SignatureHelpProvider = new SignatureHelpOptions
                {
                    TriggerCharacters = new[] { " " },
                    RetriggerCharacters = new[] { " " }
                },
                DocumentSymbolProvider = true,
                DefinitionProvider = true,
                ReferencesProvider = true,
                DocumentHighlightProvider = true,
                FoldingRangeProvider = true,
                RenameProvider = true,
                DocumentFormattingProvider = true,
                CodeActionProvider = new CodeActionOptions
                {
                    CodeActionKinds = new[]
                    {
                        CodeActionKind.QuickFix,
                        CodeActionKind.Refactor
                    }
                },
                // A lens over every `section` declaration: the section's length, its layers
                // and where the forms name it (LilySharpLanguageServer.CodeLens.cs).
                CodeLensProvider = new CodeLensOptions { ResolveProvider = false },
                SemanticTokensOptions = new SemanticTokensOptions
                {
                    Full = true,
                    Legend = new SemanticTokensLegend
                    {
                        TokenTypes = new[]
                        {
                            SemanticTokenTypes.Keyword,
                            SemanticTokenTypes.Variable,
                            SemanticTokenTypes.Number,
                            SemanticTokenTypes.String,
                            SemanticTokenTypes.Comment,
                            SemanticTokenTypes.Operator,
                            "pitch",           // Custom: note pitches
                            "articulation",    // Custom: @staccato, @accent
                            "dynamic",         // Custom: \p, \f
                            // The three DECLARED NAMES. ⚠️ package.json pinned colours for
                            // `section` and `phrase` from the beginning and this legend did
                            // not declare them, so those two rules named types nothing ever
                            // emitted: a section name took whatever the theme gave its
                            // TextMate scope, which is orange in the 2026 default themes and
                            // NOTHING AT ALL in Dark+ (measured 2026-08-23). A pinned colour
                            // and an unwired legend look identical from the file that pins it.
                            //
                            // ⚠️ A name is also not something the TextMate grammar could
                            // resolve. It reads a line at a time, so it can see that
                            // `form { A }` writes an A and cannot see whether a
                            // `section A { … }` exists to give it meaning. The tree can, and
                            // that is why the form's names are coloured from here.
                            "part",            // Custom: the name in `part NAME { … }`
                            "section",         // Custom: `section NAME { … }`, and each
                                               //         RESOLVED reference to it in a form
                            "phrase"           // Custom: the name in `phrase NAME { … }`
                        },
                        TokenModifiers = Array.Empty<string>()
                    }
                }
            }
        };
    }

    [JsonRpcMethod(Methods.InitializedName)]
    public void Initialized()
    {
        // Client is ready
    }

    // Applied live when the user changes a lilysharp.* setting — the client pushes
    // the new values here, so e.g. completion.flatSpelling takes effect on the next
    // completion without a window reload. The next Completion() reads the updated
    // field. Settings shape matches initializationOptions: { completion: { … } }.
    [JsonRpcMethod(Methods.WorkspaceDidChangeConfigurationName, UseSingleObjectParameterDeserialization = true)]
    public void DidChangeConfiguration(DidChangeConfigurationParams @params)
    {
        _flatSpellingContracted = ParseFlatSpellingContracted(
            @params.Settings as Newtonsoft.Json.Linq.JObject);
        // A music font found in a new folder changes every picture: the preview sessions keep
        // their layouts, so they are dropped and the next render compiles afresh.
        if (ApplyFontPaths(@params.Settings as Newtonsoft.Json.Linq.JObject))
            lock (_svgSessionLock)
                _svgSessions.Clear();
        // (the library's folders: the next expansion of a book looks in them)
        ApplyLibraryFolders(@params.Settings as Newtonsoft.Json.Linq.JObject);
    }

    /// <summary>The <c>.lys</c> files a <c>using "…"</c> of the document can name (<c>lilysharp/usingFiles</c>): the
    /// editor offers them as it is typed — beside the book first, then the library's — each by the path to write,
    /// its extension too (owner's decision 2026-12-01).</summary>
    [JsonRpcMethod("lilysharp/usingFiles", UseSingleObjectParameterDeserialization = true)]
    public Task<UsingFilesResponse> UsingFilesAsync(UsingTargetParams @params, CancellationToken token)
        => OffDispatch(() => new UsingFilesResponse
        {
            Files = [.. LilySharp.Core.Parser.UsingExpander.Offered(FilePathOf(@params.TextDocument.Uri))
                .Select(f => new UsingFile { Path = f.Path, Folder = f.Folder })],
        }, token);

    /// <summary>The file a <c>using "…"</c> of the document reads (<c>lilysharp/usingTarget</c>): the editor's
    /// Ctrl+click on the path opens it in an editor (owner's request 2026-12-01). Null
    /// when none is found; <c>Looked</c> says where it looked.</summary>
    [JsonRpcMethod("lilysharp/usingTarget", UseSingleObjectParameterDeserialization = true)]
    public Task<UsingTargetResponse> UsingTargetAsync(UsingTargetParams @params, CancellationToken token)
        => OffDispatch(() =>
        {
            string from = FilePathOf(@params.TextDocument.Uri);
            string dir = Path.GetDirectoryName(Path.GetFullPath(from)) ?? "";
            return new UsingTargetResponse
            {
                Path = LilySharp.Core.Parser.UsingExpander.Resolve(@params.Path ?? "", from),
                Looked = [.. LilySharp.Core.Parser.UsingExpander.Candidates(@params.Path ?? "", dir)],
            };
        }, token);

    [JsonRpcMethod(Methods.ShutdownName)]
    public object? Shutdown()
    {
        return null;
    }

    [JsonRpcMethod(Methods.ExitName)]
    public void Exit()
    {
        Environment.Exit(0);
    }

    // ========== Text Document Synchronization ==========

    [JsonRpcMethod(Methods.TextDocumentDidOpenName, UseSingleObjectParameterDeserialization = true)]
    public void DidOpen(DidOpenTextDocumentParams @params)
    {
        var uri = @params.TextDocument.Uri;
        var text = @params.TextDocument.Text;
        var version = @params.TextDocument.Version;

        var doc = _documentManager.OpenOrUpdate(uri, text, version);
        // Off the dispatch thread (debounce 0): the semantic validation pass costs
        // 148-218 ms on a 1000-measure book, and a synchronous publish here blocked
        // every queued request behind the open (2026-08-26 review, finding 1-2).
        ScheduleDiagnostics(doc, debounceMs: 0);
    }

    [JsonRpcMethod(Methods.TextDocumentDidChangeName, UseSingleObjectParameterDeserialization = true)]
    public void DidChange(DidChangeTextDocumentParams @params)
    {
        // Timed for SvgTiming.LastDidChangeMs: this handler runs ON the dispatch thread
        // (notifications stay synchronous — see OffDispatch), so its time is time no
        // other message, the svg request included, can be read.
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            DidChangeCore(@params);
        }
        finally
        {
            System.Threading.Volatile.Write(ref _lastDidChangeMs,
                System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    private void DidChangeCore(DidChangeTextDocumentParams @params)
    {
        var uri = @params.TextDocument.Uri;
        var version = @params.TextDocument.Version;

        if (@params.ContentChanges.Length > 0)
        {
            // Check if any change has a Range (incremental) or not (full)
            var hasRange = @params.ContentChanges.Any(c => c.Range != null);

            Document doc;
            if (hasRange)
            {
                // Incremental sync
                doc = _documentManager.ApplyChanges(uri, @params.ContentChanges, version);
            }
            else
            {
                // Full sync fallback
                var text = @params.ContentChanges[^1].Text;
                doc = _documentManager.OpenOrUpdate(uri, text, version);
            }
            ScheduleDiagnostics(doc);
        }
    }

    [JsonRpcMethod(Methods.TextDocumentDidCloseName, UseSingleObjectParameterDeserialization = true)]
    public void DidClose(DidCloseTextDocumentParams @params)
    {
        CancelPendingDiagnostics(@params.TextDocument.Uri);
        _documentManager.Close(@params.TextDocument.Uri);
        DropSvgSession(@params.TextDocument.Uri);

        // Clear diagnostics — sent BY NAME (see PublishDiagnostics for why NotifyAsync,
        // which sends params positionally, is wrong here).
        _rpc.NotifyWithParameterObjectAsync(Methods.TextDocumentPublishDiagnosticsName, new PublishDiagnosticParams
        {
            Uri = @params.TextDocument.Uri,
            Diagnostics = []
        });
    }

    [JsonRpcMethod(Methods.TextDocumentDidSaveName, UseSingleObjectParameterDeserialization = true)]
    public void DidSave(DidSaveTextDocumentParams @params)
    {
        if (@params.Text != null)
        {
            // A save carries no version; preserve the current one instead of letting
            // it reset to 0 (which is below any live didChange version and would make
            // a pending debounced diagnostics run mis-decide it is stale).
            var uri = @params.TextDocument.Uri;
            var version = _documentManager.GetDocument(uri)?.Version ?? 0;
            var doc = _documentManager.OpenOrUpdate(uri, @params.Text, version);
            // Off the dispatch thread, like DidOpen above: a synchronous publish
            // stalled the save's svg refresh (and any queued didChange) for the
            // full validation pass.
            ScheduleDiagnostics(doc, debounceMs: 0);
        }
    }

    // ========== Diagnostics ==========

    /// <summary>
    /// Schedules a debounced diagnostics run for the document. A newer change
    /// to the same document cancels the pending run; the run also re-checks
    /// that its document is still the latest version before publishing.
    /// <paramref name="debounceMs"/> 0 = publish as soon as possible but still
    /// OFF the RPC dispatch thread and still supersedable (didOpen / didSave).
    /// </summary>
    private void ScheduleDiagnostics(Document doc, int debounceMs = DiagnosticsDebounceMs)
    {
        CancellationToken token;
        lock (_diagnosticsGate)
        {
            if (_pendingDiagnostics.TryGetValue(doc.Uri, out var old))
            {
                old.Cancel();
                old.Dispose();
            }
            var cts = new CancellationTokenSource();
            _pendingDiagnostics[doc.Uri] = cts;
            token = cts.Token;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(debounceMs, token);

                // Yield to the preview. The validation pass is the other computation a
                // keystroke starts, and MEASURED in a user's editor (2026-09-04, a 3-page
                // bass book) it ran 400 ms per keystroke right on top of the render, whose
                // own time went from 31 ms to 562 ms on the keystrokes it overlapped. The
                // Problems panel can wait a few hundred ms; the picture cannot. So while
                // an svg request is in flight or was answered within the last
                // SvgQuietMs, keep sleeping — a new keystroke cancels this run anyway.
                while (SvgActivityAgeMs() < SvgQuietMs)
                    await Task.Delay(SvgQuietMs, token);

                // Drop if the document moved on (or was closed) while we slept.
                var current = _documentManager.GetDocument(doc.Uri);
                if (current == null || current.Version != doc.Version)
                    return;

                // The token rides INTO the pass: a keystroke that arrives mid-pass cancels
                // it between validators instead of letting the whole pass (measured
                // 148–218 ms on a 1000-measure book, 400 ms on a real one) finish on top
                // of the render that keystroke started, only to be dropped at the version
                // check below (session 395).
                PublishDiagnostics(doc, token);
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer change — nothing to do.
            }
        }, CancellationToken.None);
    }

    private void CancelPendingDiagnostics(Uri uri)
    {
        lock (_diagnosticsGate)
        {
            if (_pendingDiagnostics.Remove(uri, out var cts))
            {
                cts.Cancel();
                cts.Dispose();
            }
        }
    }

    private void PublishDiagnostics(Document doc, CancellationToken token = default)
    {
        // Timed for the svg response's SvgTiming.DiagnosticsLastMs: this is the other
        // computation a keystroke starts, and it shares the machine with the render.
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            PublishDiagnosticsCore(doc, token);
        }
        finally
        {
            System.Threading.Volatile.Write(ref _lastDiagnosticsMs,
                System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    private void PublishDiagnosticsCore(Document doc, CancellationToken token)
    {
        var diagnostics = new List<LilySharp.Lsp.Protocol.Diagnostic>();

        // Parser diagnostics
        foreach (var d in doc.Tree.Diagnostics)
        {
            diagnostics.Add(ConvertDiagnostic(d, doc.Text));
        }

        // Include resolution + semantic diagnostics — every validator via the shared
        // registry (same set the CLI's `check` runs, so the two can never drift), over the
        // tree with `using` directives RESOLVED.
        //
        // ⚠️ It used to run over doc.Tree, the unexpanded one, while the preview and the
        // exports expanded. So a piece split across files was told by the Problems panel
        // that the parts it declares elsewhere were undefined — errors on a correct file,
        // beside a preview that drew it perfectly. And LYS0028, the warning that names a
        // `using` resolving to nothing, could never have reached the panel at all, because
        // nothing on this path resolved a `using`.
        //
        // Defensive: a validator that throws on a broken tree must NOT blank the Problems
        // panel — the parser diagnostics (which usually explain the breakage) still publish.
        //
        // The collector-backed validators borrow the preview's collect of this very tree
        // when a render session has one (DocumentDiagnostics(Document, ·) → PreviewCollectFor):
        // the pass runs AFTER the preview by design (the SvgQuietMs wait above), so on a
        // settled keystroke the collect is there to lend.
        try
        {
            var semantic = new List<(LilySharp.Core.Syntax.Diagnostic Core, LilySharp.Lsp.Protocol.Diagnostic Lsp)>();
            foreach (var d in DocumentDiagnosticsOnce(doc, token))
                semantic.Add((d, ConvertDiagnostic(d, doc.Text, doc.Uri)));
            RaiseUnsureMarks(doc.Tree, doc.Uri, semantic);
            diagnostics.AddRange(semantic.Select(s => s.Lsp));
        }
        catch (OperationCanceledException)
        {
            // Superseded mid-pass: publish NOTHING (a partial list would clear real
            // squiggles), the newer change's own run publishes the whole set.
            return;
        }
        catch
        {
            // Swallow: keep the syntax diagnostics collected above. A validator crash is a
            // Lily# bug, not something the author can act on, and must not take down the LSP.
        }

        // Superseded between the last validator and the publish: same reason.
        if (token.IsCancellationRequested)
            return;

        // publishDiagnostics params must be sent BY NAME (a single object). NotifyAsync
        // sends a single argument POSITIONALLY (params: [obj]); the client then rejects it
        // ("defines parameters by name but received parameters by position") and drops the
        // diagnostics. NotifyWithParameterObjectAsync sends the object as params directly.
        _rpc.NotifyWithParameterObjectAsync(Methods.TextDocumentPublishDiagnosticsName, new PublishDiagnosticParams
        {
            Uri = doc.Uri,
            Diagnostics = [.. diagnostics]
        });

        SchedulePageChecks(doc, diagnostics, token);
    }

    /// <summary>How long the text must rest after the keystroke pass has published before the
    /// page checks run (<see cref="SemanticValidation.RunPageChecks"/>).</summary>
    internal const int PageChecksIdleMs = 1500;

    /// <summary>How many page-check passes have run to their publish — for tests.</summary>
    internal int PageCheckPasses => System.Threading.Volatile.Read(ref _pageCheckPasses);

    private int _pageCheckPasses;

    /// <summary>
    /// The page checks' own pass: the warnings that need the score laid out (LYS4078, a
    /// cross-staff note in the other staff's notes), published merged with what the keystroke
    /// pass just published (<paramref name="published"/>).
    /// </summary>
    /// <remarks>
    /// ⚠️ NOT IN THE KEYSTROKE PASS: a layout of the whole score per settled keystroke is what
    /// sessions 1108-1110 took out of the editor. MEASURED 2026-11-13 (Lab
    /// sessions/p1226/md/crosswarn, a four-page song with 129 moved notes): the page checks
    /// cost about three times the whole keystroke pass. So they start only after the text has
    /// rested <see cref="PageChecksIdleMs"/> past that pass, never while a preview render is
    /// running or just answered (the same yield as the keystroke pass), and under that pass's
    /// own token: the next edit cancels the wait, and a pass already running gives up between
    /// its collect, its layout and its drawing and publishes nothing. A file with no
    /// <c>@cross</c> schedules nothing.
    /// <para>
    /// Not taken from the preview's render, which would cost no layout: the SVG backend records
    /// no ink boxes (the check reads the boxes backend's), the preview may be showing another
    /// score of the file, and the music font the drawing reads is held per thread.
    /// </para>
    /// <para>
    /// Until this pass publishes, the panel shows the keystroke pass's list alone: after an
    /// edit a page warning is gone for the idle time and comes back.
    /// </para>
    /// </remarks>
    private void SchedulePageChecks(Document doc, List<LilySharp.Lsp.Protocol.Diagnostic> published,
        CancellationToken token)
    {
        if (!SemanticValidation.HasPageChecks(doc.Tree))
            return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(PageChecksIdleMs, token);
                while (SvgActivityAgeMs() < SvgQuietMs)
                    await Task.Delay(SvgQuietMs, token);
                var current = _documentManager.GetDocument(doc.Uri);
                if (current == null || current.Version != doc.Version)
                    return;
                var page = PageDiagnostics(doc, token);
                if (page.Count == 0 || token.IsCancellationRequested)
                    return;
                var merged = new List<LilySharp.Lsp.Protocol.Diagnostic>(published);
                foreach (var d in page)
                    merged.Add(ConvertDiagnostic(d, doc.Text, doc.Uri));
                System.Threading.Interlocked.Increment(ref _pageCheckPasses);
                await _rpc.NotifyWithParameterObjectAsync(Methods.TextDocumentPublishDiagnosticsName, new PublishDiagnosticParams
                {
                    Uri = doc.Uri,
                    Diagnostics = [.. merged]
                });
            }
            catch (OperationCanceledException)
            {
                // Superseded by a newer change — its own passes publish.
            }
            catch
            {
                // A page check that throws is a Lily# bug, not the author's: the keystroke
                // pass's list stays as published.
            }
        }, CancellationToken.None);
    }

    /// <summary>The page checks' diagnostics that belong to <paramref name="doc"/>, over the
    /// tree with its <c>using</c> directives resolved, as the keystroke pass's are
    /// (<see cref="DocumentDiagnostics(Document, CancellationToken, out bool)"/>).</summary>
    internal static IReadOnlyList<LilySharp.Core.Syntax.Diagnostic> PageDiagnostics(Document doc, CancellationToken token)
    {
        var (tree, _) = ExpandUsings(doc.Text, doc.Tree,
            FilePathOf(doc.Uri),
            IncludeFiles.Read);
        var result = new List<LilySharp.Core.Syntax.Diagnostic>();
        foreach (var d in SemanticValidation.RunPageChecks(tree, token))
            if (d.Span.Start < doc.Text.Length)
                result.Add(d);
        return result;
    }

    /// <summary>
    /// An OMR reader's marks it is unsure of become warnings; every other <c>@todo</c> stays the
    /// information it is (owner's decision 2026-10-12). The side file <c>x.omr.json</c> beside
    /// <c>x.lys</c> gives each key its <c>confidence</c>; a mark the file lists below
    /// <see cref="OmrSideFile.WarnBelow"/> is raised, so F8 reaches it first.
    /// </summary>
    internal static void RaiseUnsureMarks(SyntaxTree tree, Uri uri,
        IReadOnlyList<(LilySharp.Core.Syntax.Diagnostic Core, LilySharp.Lsp.Protocol.Diagnostic Lsp)> diagnostics)
    {
        if (!uri.IsFile || !diagnostics.Any(d => d.Core.Code == DiagnosticCodes.TodoMark))
            return;
        var sure = OmrSideFile.Confidences(System.IO.Path.ChangeExtension(FilePathOf(uri), ".omr.json"));
        if (sure.Count == 0)
            return;
        var marks = TodoMarksOf(tree);
        foreach (var (core, lsp) in diagnostics)
        {
            if (core.Code != DiagnosticCodes.TodoMark)
                continue;
            string? key = null;
            foreach (var m in marks)
                if (m.Start <= core.Span.Start && core.Span.End <= m.End) { key = m.Key; break; }
            if (OmrSideFile.Raises(sure, key))
                lsp.Severity = LspDiagnosticSeverity.Warning;
        }
    }

    internal static LilySharp.Lsp.Protocol.Diagnostic ConvertDiagnostic(
        LilySharp.Core.Syntax.Diagnostic d, string text, Uri? uri = null)
    {
        LspRange RangeOf(LilySharp.Core.Syntax.TextSpan span)
        {
            var (start, end) = TrimSpanToInk(text, span.Start, span.Start + span.Length);
            var (startLine, startCol) = GetLineAndColumn(text, start);
            var (endLine, endCol) = GetLineAndColumn(text, end);
            return new LspRange
            {
                Start = new Position(startLine, startCol),
                End = new Position(endLine, endCol)
            };
        }

        return new LilySharp.Lsp.Protocol.Diagnostic
        {
            Range = RangeOf(d.Span),
            // The places the diagnostic is about besides its own — the Problems panel lists
            // them under it, each a link (a section's layers, for LYS2007). Needs the
            // document's URI, which only the publish path hands in.
            RelatedInformation = uri == null || d.Related.Count == 0
                ? null
                : d.Related.Select(r => new LilySharp.Lsp.Protocol.DiagnosticRelatedInformation
                {
                    Location = new LilySharp.Lsp.Protocol.Location { Uri = uri, Range = RangeOf(r.Span) },
                    Message = r.Message,
                }).ToArray(),
            Severity = d.Severity switch
            {
                CoreDiagnosticSeverity.Error => LspDiagnosticSeverity.Error,
                CoreDiagnosticSeverity.Warning => LspDiagnosticSeverity.Warning,
                CoreDiagnosticSeverity.Info => LspDiagnosticSeverity.Information,
                _ => LspDiagnosticSeverity.Hint
            },
            Code = d.Code,
            Source = "Lily#",
            Message = d.Message
        };
    }

    // Canonical offset → (line, character) conversion. Delegates to
    // GetLineAndCharacter so every feature agrees on line breaks — the old
    // body counted only '\n', so on a lone-'\r' (classic-Mac) file diagnostics/
    // hover/go-to-def reported different lines than rename/highlight.
    private static (int line, int col) GetLineAndColumn(string text, int position)
        => GetLineAndCharacter(text, position);

    // Shrinks a diagnostic span to its INK — the range without leading/trailing
    // whitespace. A composite node's Span (GreenSyntaxNode does not compute its
    // own leading/trailing trivia) reaches to the FULL span, so the whitespace
    // before its first token would push the squiggle left of the code (and the
    // whitespace/newline after its last token would drag it right, even onto the
    // next line). A token-derived span has no interior whitespace at its ends, so
    // this is a no-op for those. An all-whitespace span (defensive — a real
    // diagnostic points at code) is left untouched rather than collapsed.
    internal static (int start, int end) TrimSpanToInk(string text, int start, int end)
    {
        start = Math.Clamp(start, 0, text.Length);
        end = Math.Clamp(end, start, text.Length);
        int s = start, e = end;
        while (s < e && char.IsWhiteSpace(text[s])) s++;
        while (e > s && char.IsWhiteSpace(text[e - 1])) e--;
        return s < e ? (s, e) : (start, end);
    }

}
