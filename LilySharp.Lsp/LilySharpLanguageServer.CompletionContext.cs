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
using LilySharp.Core;
using LilySharp.Core.Editing;
using LilySharp.Lsp.Protocol;
using StreamJsonRpc;
using LilySharp.Core.Syntax;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Music;
using LilySharp.Core.Rendering;
using SkiaSharp;
using LspRange = LilySharp.Lsp.Protocol.Range;
using LspDiagnosticSeverity = LilySharp.Lsp.Protocol.DiagnosticSeverity;
using CoreDiagnosticSeverity = LilySharp.Core.Syntax.DiagnosticSeverity;
using CoreDiagnostic = LilySharp.Core.Syntax.Diagnostic;

namespace LilySharp.Lsp;

public sealed partial class LilySharpLanguageServer
{
    // ========== Completion context scanning ==========

    /// <summary>
    /// True when <paramref name="offset"/> sits inside a <c>chords [name] { … }</c>
    /// block — INCLUDING a <c>section</c> nested in one (the by-part chord track).
    /// This matches the NAMED form too
    /// (<c>chords harmony {</c>, whose word before the brace is the name). Used to
    /// offer chord entries: the diatonic chords, and quality tokens after ':'.
    /// </summary>
    /// <remarks>
    /// ⚠️ It claims a SECTIONED track's own body too, where the entries do not belong —
    /// <see cref="CompletionContext.ChordsTrackBody"/> and
    /// <see cref="CompletionContext.AfterSection"/> outrank it at the call site. It stays
    /// this wide on purpose: the question it answers is "could a chord be written under
    /// here", which a flat track's body still answers yes to.
    /// </remarks>
    internal static bool IsInsideChordsBlock(string text, int offset)
    {
        // The INTRODUCING keyword of each still-open block (for `chords harmony {` and
        // `section A {` it is one word before the name, so a two-word lookback).
        var frames = ScanOpenBlocks(text, offset, ReadFrame);
        // Inside a chords block, or a section nested inside one (skip section levels).
        for (int i = frames.Count - 1; i >= 0; i--) // innermost first
        {
            var f = frames[i];
            string keyword = f.Prefix is "chords" or "lyrics" or "section" or "part" ? f.Prefix : f.Name;
            if (keyword == "chords") return true;
            if (keyword == "section") continue;
            return false;
        }
        return false;
    }

    /// <summary>
    /// The keyword introducing the innermost still-open <c>keyword { … }</c> block
    /// at <paramref name="offset"/> (e.g. "structure", "chords", "section"),
    /// or null at the top level. Used to scope completions to the block kind.
    /// </summary>
    internal static string? InnermostOpenBlock(string text, int offset)
        => InnermostOpenBlock(new BlockContextScan(text, offset).Stack);

    /// <summary>
    /// True when <paramref name="offset"/> sits inside a <c>fonts { … }</c> block.
    /// </summary>
    /// <remarks>
    /// The block is UNNAMED, so its introducing keyword is the frame's
    /// <see cref="BlockFrame.Name"/> — the word immediately before the <c>{</c>. A font
    /// block never nests, so the innermost frame is the whole test.
    /// </remarks>
    internal static bool IsInsideFontBlock(string text, int offset)
        // Unnamed: the word before `{` is `fonts` (the frame's Name). NAMED —
        // `fonts house {` — the word before `{` is the NAME and `fonts` is one
        // word further back (the frame's Prefix), the same shape as a part block.
        => IsInsideFontBlock(new BlockContextScan(text, offset).Stack);

    /// <summary>
    /// True when <paramref name="offset"/> sits inside a <c>paper { … }</c> block;
    /// <paramref name="inSpacingBlock"/> is true when it sits one level deeper, in a
    /// nested spacing block (<c>systemSystemSpacing { | }</c>) — the innermost frame is
    /// then the spacing key and <c>paper</c> is the frame outside it.
    /// </summary>
    internal static bool IsInsidePaperBlock(string text, int offset, out bool inSpacingBlock)
        // A frame is a paper block when `paper` is the word before its `{` (unnamed)
        // or one word further back (named — `paper wide {`, the part-block shape).
        => IsInsidePaperBlock(new BlockContextScan(text, offset).Stack, out inSpacingBlock);

    /// <summary>
    /// True when <paramref name="offset"/> sits inside a <c>part &lt;name&gt; { … }</c>
    /// body. <see cref="InnermostOpenBlock"/> cannot answer this: the word before a
    /// part's <c>{</c> is the part NAME, so the introducing <c>part</c> keyword is one
    /// word further back — which is also what tells a declaration (<c>part rh {</c>)
    /// apart from a section-body part reference (<c>rh {</c>).
    /// </summary>
    internal static bool IsInsidePartBlock(string text, int offset)
        => IsInsidePartBlock(new BlockContextScan(text, offset).Stack);

    /// <summary>
    /// True when <paramref name="offset"/> sits directly inside a container that holds
    /// by-part inner sections — a <c>part</c>, <c>lyrics</c> or <c>chords</c> block.
    /// Used to offer the document's not-yet-used section names after <c>section</c>.
    /// </summary>
    /// <remarks>
    /// ⚠️ The <c>chords</c> track was EXCLUDED until 2026-09-12, on the grounds that its
    /// body completes the chord vocabulary and is intercepted before this ever runs. That
    /// was true of the CELL and false of the track: a sectioned <c>chords prog { section A
    /// { … } ▮ }</c> holds cells, so <c>section ▮</c> there belongs to the section names —
    /// see <see cref="CompletionContext.ChordsTrackBody"/> for the other half of the same
    /// user report.
    /// </remarks>
    internal static bool IsInsideSectionContainer(string text, int offset)
        // The introducing keyword is the Prefix for a NAMED block (`lyrics words {`) but
        // the Name for an UNNAMED one (`lyrics {`, whose name is optional): FrameKeyword
        // picks whichever holds the keyword, as IsInsideChordsBlock does.
        => IsInsideSectionContainer(new BlockContextScan(text, offset).Stack);

    /// <summary>The keyword introducing a block frame: the <see cref="BlockFrame.Prefix"/> for
    /// a NAMED block (<c>lyrics words {</c> → "lyrics"), else the <see cref="BlockFrame.Name"/>
    /// for an unnamed one (<c>lyrics {</c> → "lyrics").</summary>
    private static string FrameKeyword(BlockFrame f)
        => f.Prefix is "part" or "lyrics" or "chords" or "section" ? f.Prefix
            // `lyrics w language english {`: a frame reads two words, the clause's.
            : f.Prefix == LilySharp.Core.Music.LyricLanguage.Keyword && LilySharp.Core.Music.LyricLanguage.CodeOf(f.Name) != null ? "lyrics"
            : f.Name;

    /// <summary>
    /// True when <paramref name="offset"/> sits DIRECTLY inside a top-level
    /// <c>lyrics [name] { }</c> track — the innermost open block is that lyrics block AND it
    /// is not nested in a <c>section</c> / <c>part</c> (a note-bound section cell like
    /// <c>section A { melody {} lyrics {} }</c> holds syllables, not <c>section</c> entries).
    /// A top-level track has no enclosing block, so the lyrics frame is the ONLY open one.
    /// </summary>
    internal static bool IsInsideTopLevelLyricsBlock(string text, int offset)
        => IsInsideTopLevelLyricsBlock(new BlockContextScan(text, offset).Stack);

    /// <summary>
    /// True when <paramref name="offset"/> sits DIRECTLY inside a top-level
    /// <c>section [name] { }</c> — the innermost (and only) open block is that section. A
    /// section nested in a <c>part</c> is a by-part cell (its body is that part's music,
    /// not part blocks), so it is excluded.
    /// </summary>
    internal static bool IsInsideTopLevelSectionBody(string text, int offset)
        => IsInsideTopLevelSectionBody(new BlockContextScan(text, offset).Stack);

    /// <summary>True when the document declares at least one part, with a body or bare.</summary>
    private static bool HasDeclaredParts(string text)
        => DeclaredPartNamesOf(text).Count > 0;

    /// <summary>
    /// When the caret ends a <c>tempo</c> run that has its bpm and no feel word yet —
    /// <c>tempo 100 |</c>, <c>tempo "Allegro" 4. = 72|</c>, <c>tempo Comodo 84 |</c> — the
    /// bpm as written and whether the caret still TOUCHES it (no space typed yet); null
    /// anywhere else.
    /// </summary>
    /// <remarks>
    /// The run's shape is <see cref="TempoValue.FromTokens"/>'s: an optional marking (a
    /// quoted string, or a bare word in the first position), an optional <c>unit[.] =</c>,
    /// then the bpm. A run that already carries a feel word does not match, since the
    /// bpm must be its last item, and a leading feel word (<c>tempo swing 100</c>) is not
    /// taken for a marking. A string never spans lines, so the run is read on its line.
    /// </remarks>
    internal static (string Bpm, bool Touching)? TempoBpmBeforeCaret(string text, int offset)
    {
        int lineStart = text.LastIndexOf('\n', Math.Max(0, offset - 1)) + 1;
        if (offset < lineStart) return null;
        var m = TempoBpmRunRegex().Match(text, lineStart, offset - lineStart);
        if (!m.Success || m.Index + m.Length != offset) return null;
        if (m.Groups["word"].Success && TempoValue.IsFeelWord(m.Groups["word"].Value)) return null;
        return (m.Groups["bpm"].Value, m.Groups["space"].Length == 0);
    }

    [GeneratedRegex("""(?:^|(?<=[\s{]))tempo\s+(?:"[^"\n]*"\s*|(?<word>[A-Za-z]\w*)\s+)?(?:\d+\.*\s*=\s*)?(?<bpm>\d+)(?<space>[ \t]*)$""")]
    private static partial Regex TempoBpmRunRegex();

    /// <summary>
    /// When the caret ends a <c>tempo</c> run whose last item is its feel word —
    /// <c>tempo 100 swing |</c>, <c>tempo "Allegro" 4 = 132 shuffle|</c>, <c>tempo swing |</c>
    /// (the equation alone) — the feel
    /// word as written and whether the caret still TOUCHES it; null anywhere else
    /// (a run that already names its note value, <c>swing 16</c>, does not match).
    /// </summary>
    /// <remarks>The run before the feel word is <see cref="TempoBpmBeforeCaret"/>'s.</remarks>
    internal static (string Word, bool Touching)? TempoFeelBeforeCaret(string text, int offset)
    {
        int lineStart = text.LastIndexOf('\n', Math.Max(0, offset - 1)) + 1;
        if (offset < lineStart) return null;
        var m = TempoFeelRunRegex().Match(text, lineStart, offset - lineStart);
        if (!m.Success || m.Index + m.Length != offset) return null;
        if (!TempoValue.IsFeelWord(m.Groups["feel"].Value)) return null;
        if (m.Groups["word"].Success && TempoValue.IsFeelWord(m.Groups["word"].Value)) return null;
        return (m.Groups["feel"].Value, m.Groups["space"].Length == 0);
    }

    /// <summary>Whether the run <see cref="TempoFeelBeforeCaret"/> matched has a count before
    /// its feel word (<c>tempo "Swing" 4 = 120 swing |</c>, not <c>tempo swing |</c>): only a
    /// count can be hidden, so only then is <c>bare</c> offered beside the swung values.</summary>
    internal static bool TempoFeelRunHasCount(string text, int offset)
    {
        int lineStart = text.LastIndexOf('\n', Math.Max(0, offset - 1)) + 1;
        return offset >= lineStart && TempoFeelBeforeCaret(text, offset) is not null
            && TempoFeelRunRegex().Match(text, lineStart, offset - lineStart).Groups["bpm"].Success;
    }

    [GeneratedRegex("""(?:^|(?<=[\s{]))tempo\s+(?:"[^"\n]*"\s*|(?<word>[A-Za-z]\w*)\s+)?(?:(?:\d+\.*\s*=\s*)?(?<bpm>\d+)[ \t]+)?(?<feel>[A-Za-z]+)(?<space>[ \t]*)$""")]
    private static partial Regex TempoFeelRunRegex();

    /// <summary>
    /// True when <paramref name="offset"/> sits inside a <c>"…"</c> string literal.
    /// Strings never span lines, so an odd number of quotes between the line start
    /// and the cursor means the cursor is inside one.
    /// </summary>
    internal static bool IsInsideStringLiteral(string text, int offset)
    {
        int quotes = 0;
        for (int i = offset - 1; i >= 0 && text[i] != '\n'; i--)
            if (text[i] == '"')
                quotes++;
        return (quotes & 1) == 1;
    }

    /// <summary>
    /// When <paramref name="offset"/> sits inside a <c>"…"</c> string, the bare keyword
    /// that INTRODUCES that string — the word immediately before its opening quote
    /// (e.g. "serif" in <c>fonts { serif "Noto|" }</c>, "title" in <c>title "My Song|"</c>). Empty
    /// when not in a string or when no bare word precedes the quote. Lets a value
    /// completion key off the directive that owns the string the caret is in, so the
    /// caret is served whether it sits just before the quote (<c>font |</c>) or already
    /// inside it (<c>font "|"</c>).
    /// </summary>
    internal static string KeywordBeforeCurrentString(string text, int offset)
    {
        if (!IsInsideStringLiteral(text, offset))
            return "";
        // Walk back to the opening quote of the current (line-bounded) string.
        int i = offset - 1;
        while (i >= 0 && text[i] != '"' && text[i] != '\n') i--;
        if (i < 0 || text[i] != '"')
            return "";
        // The bare word before that quote (WordBeforeCursor skips the whitespace).
        return WordBeforeCursor(text, i);
    }

    /// <summary>
    /// Sequential string/comment state machine for the brace scanners below: call
    /// for each index i = 0,1,2,… in order; it returns true when <c>text[i]</c> is
    /// live code, false inside a <c>"…"</c> string (line-bounded, matching
    /// <see cref="IsInsideStringLiteral"/>), a <c>//</c> line comment, or a
    /// <c>/* … */</c> block comment. Without this the scanners counted braces that
    /// sit in strings/comments (e.g. <c>title "a {b"</c>) and mis-detected context.
    /// </summary>
    private static bool IsCodeChar(string text, int i,
        ref bool inString, ref bool inLineComment, ref bool inBlockComment)
    {
        char c = text[i];
        if (inLineComment)
        {
            if (c == '\n') inLineComment = false;
            return false;
        }
        if (inBlockComment)
        {
            if (c == '/' && i > 0 && text[i - 1] == '*') inBlockComment = false;
            return false;
        }
        if (inString)
        {
            if (c == '"' || c == '\n') inString = false;
            return false;
        }
        if (c == '"') { inString = true; return false; }
        if (c == '/' && i + 1 < text.Length)
        {
            if (text[i + 1] == '/') { inLineComment = true; return false; }
            if (text[i + 1] == '*') { inBlockComment = true; return false; }
        }
        return true;
    }

    /// <summary>
    /// Precomputes, for indices <c>0..length-1</c>, whether each character is live
    /// code (not in a string/comment). Lets a BACKWARD scanner ignore braces in
    /// strings/comments, which the forward <see cref="IsCodeChar"/> state machine
    /// cannot answer out of order.
    /// </summary>
    private static bool[] CodeMask(string text, int length)
    {
        var mask = new bool[length];
        bool inString = false, inLine = false, inBlock = false;
        for (int i = 0; i < length; i++)
            mask[i] = IsCodeChar(text, i, ref inString, ref inLine, ref inBlock);
        return mask;
    }

    /// <summary>
    /// Forward-scans <paramref name="text"/> over <c>[0, offset)</c>, maintaining
    /// the stack of still-open <c>{ … }</c> blocks (braces inside strings/comments
    /// ignored via <see cref="IsCodeChar"/>). For each opening brace,
    /// <paramref name="atOpenBrace"/> computes the payload pushed onto the stack;
    /// the returned list is outermost-first, so <c>[^1]</c> is the innermost block.
    /// This is the shared skeleton of the forward block-context scanners.
    /// </summary>
    private static List<T> ScanOpenBlocks<T>(string text, int offset, Func<string, int, T> atOpenBrace)
    {
        var stack = new List<T>();
        bool inStr = false, inLine = false, inBlock = false;
        int limit = Math.Min(offset, text.Length);
        for (int i = 0; i < limit; i++)
        {
            if (!IsCodeChar(text, i, ref inStr, ref inLine, ref inBlock)) continue;
            if (text[i] == '{') stack.Add(atOpenBrace(text, i));
            else if (text[i] == '}' && stack.Count > 0) stack.RemoveAt(stack.Count - 1);
        }
        return stack;
    }

    /// <summary>A still-open block frame: the bare word immediately before its
    /// <c>{</c> (<see cref="Name"/>) and the word before that (<see cref="Prefix"/>),
    /// so callers can tell <c>chords harmony {</c> (Prefix=chords, Name=harmony)
    /// from <c>structure {</c> (Prefix="", Name=structure).</summary>
    private readonly record struct BlockFrame(string Prefix, string Name);

    /// <summary>Reads the two bare words before <paramref name="braceIndex"/> into a
    /// <see cref="BlockFrame"/> (skipping intervening whitespace).</summary>
    private static BlockFrame ReadFrame(string text, int braceIndex)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';
        int j = braceIndex - 1;
        while (j >= 0 && char.IsWhiteSpace(text[j])) j--;
        // Skip an optional quoted display name sitting right before the brace
        // (`part melody "Violin I" {`). Without this the closing quote is read as the
        // (empty) NAME word, so `part … "…" {` is not recognized as a part block and
        // its body falls through to the music completions (note names, `break`).
        // A part may carry two — the name and the short name (`part flute "Flute" "Fl." {`):
        // skip every one (owner's report 2026-10-28: the second one hid the part).
        while (j >= 0 && text[j] == '"')
        {
            j--;                                    // past the closing quote
            while (j >= 0 && text[j] != '"') j--;   // back to the opening quote
            j--;                                    // past the opening quote
            while (j >= 0 && char.IsWhiteSpace(text[j])) j--;
        }
        int end1 = j + 1;
        while (j >= 0 && IsWordChar(text[j])) j--;
        string name = text.Substring(j + 1, end1 - (j + 1));   // word before '{' (or before the display name)
        int k = j;
        while (k >= 0 && char.IsWhiteSpace(text[k])) k--;
        int end2 = k + 1;
        while (k >= 0 && IsWordChar(text[k])) k--;
        string prefix = text.Substring(k + 1, end2 - (k + 1));  // and the one before it
        // `chords tpc for tp {` / `chords for tp {`: the `for PART` pair (2026-10-28) is not the
        // block's name — read the frame from the words before it, as if it were not written.
        if (prefix == LilySharp.Core.Semantics.ChordTrackPitch.ForWord)
        {
            int m = k;
            while (m >= 0 && char.IsWhiteSpace(text[m])) m--;
            int end3 = m + 1;
            while (m >= 0 && IsWordChar(text[m])) m--;
            string before = text.Substring(m + 1, end3 - (m + 1));
            if (before == "chords")
                return new BlockFrame("", "chords");
            int p = m;
            while (p >= 0 && char.IsWhiteSpace(text[p])) p--;
            int end4 = p + 1;
            while (p >= 0 && IsWordChar(text[p])) p--;
            if (text.Substring(p + 1, end4 - (p + 1)) == "chords")
                return new BlockFrame("chords", before);
        }
        // `condensedStaff bass {`: the clef word is the staff's, and the block is still the
        // bare-part-name group (2026-10-13) — read as if the clef were not there.
        if (IsBarePartNameGroup(prefix) && name is "treble" or "bass" or "alto" or "tenor" or "treble_8")
            return new BlockFrame("", prefix);
        // `score chords {`: the word is the score's NAME, never a block keyword — read the
        // frame as the score's, or a score named `chords` is taken for a chord track and its
        // rows complete chord names (the owner's report, 2026-10-25).
        if (prefix == "score")
            return new BlockFrame("", "score");
        return new BlockFrame(prefix, name);
    }

    /// <summary>One still-open block for <see cref="BlockContextScan"/>: the two-word
    /// <see cref="BlockFrame"/>, the score-opener judgement, AND the index of the <c>{</c>
    /// itself — all read at the same brace so one pass serves every consumer. The index is
    /// where a body's own contents begin, which <see cref="ScanStaffRow"/> reads the row
    /// from.</summary>
    private readonly record struct OpenBlock(int OpenIndex, BlockFrame Frame, bool IsScoreOpener);

    /// <summary>
    /// The one block-context scan of a completion request. <see cref="GetCompletionContext"/>
    /// used to call the <c>IsInside*</c> helpers independently, and each ran its own
    /// <see cref="ScanOpenBlocks"/> pass over <c>[0, offset)</c> — 10-15 full-document
    /// scans per keystroke on the completion hot path (completion triggers on the space
    /// that ends every note, so this IS a keystroke cost; 2026-08-26 review, finding 2-2).
    /// This scans ONCE, lazily — the early returns (an <c>@</c> or <c>\</c> trigger, a
    /// value keyword) still pay nothing — and every context predicate reads the shared
    /// stack. <see cref="RawBraceDepth"/> preserves the final fallthrough's exact
    /// arithmetic: a depth that went negative on a stray <c>}</c> is NOT the same as an
    /// empty stack, and the fallthrough's answer must not change shape on such input.
    /// </summary>
    private sealed class BlockContextScan
    {
        private readonly string _text;
        private readonly int _offset;
        private List<OpenBlock>? _stack;
        private int _rawBraceDepth;

        public BlockContextScan(string text, int offset)
        {
            _text = text;
            _offset = offset;
        }

        public List<OpenBlock> Stack
        {
            get { EnsureScanned(); return _stack!; }
        }

        public int RawBraceDepth
        {
            get { EnsureScanned(); return _rawBraceDepth; }
        }

        private void EnsureScanned()
        {
            if (_stack != null)
                return;
            var stack = new List<OpenBlock>();
            int depth = 0;
            bool inStr = false, inLine = false, inBlock = false;
            int limit = Math.Min(_offset, _text.Length);
            for (int i = 0; i < limit; i++)
            {
                if (!IsCodeChar(_text, i, ref inStr, ref inLine, ref inBlock)) continue;
                if (_text[i] == '{')
                {
                    depth++;
                    stack.Add(new OpenBlock(i, ReadFrame(_text, i), IsScoreBlockOpener(_text, i)));
                }
                else if (_text[i] == '}')
                {
                    depth--;
                    if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
                }
            }
            _stack = stack;
            _rawBraceDepth = depth;
        }
    }

    private static string? InnermostOpenBlock(List<OpenBlock> stack)
        => stack.Count > 0 ? stack[^1].Frame.Name : null;

    private static bool IsInsideFontBlock(List<OpenBlock> stack)
        => stack.Count > 0
            && (stack[^1].Frame.Name == "fonts" || stack[^1].Frame.Prefix == "fonts");

    private static bool IsInsidePaperBlock(List<OpenBlock> stack, out bool inSpacingBlock)
    {
        static bool IsPaperFrame(BlockFrame f) => f.Name == "paper" || f.Prefix == "paper";
        inSpacingBlock = false;
        if (stack.Count == 0)
            return false;
        if (IsPaperFrame(stack[^1].Frame))
            return true;
        if (stack.Count >= 2 && IsPaperFrame(stack[^2].Frame))
        {
            inSpacingBlock = true;
            return true;
        }
        return false;
    }

    /// <summary>True when the innermost open block is a <c>layout { }</c> — unnamed
    /// (<c>layout {</c>, the frame's Name) or named (<c>layout chart {</c>, its Prefix).
    /// The block has no nested level, so one frame answers.</summary>
    private static bool IsInsideLayoutBlock(List<OpenBlock> stack)
        => stack.Count > 0
            && (stack[^1].Frame.Name == "layout" || stack[^1].Frame.Prefix == "layout");

    /// <summary>How deep the caret sits in the file's shape table, the top-level
    /// <c>chordShapes { … }</c>: 1 in the table, 2 in one of its <c>section NAME { … }</c>
    /// blocks, 0 elsewhere.</summary>
    /// <remarks>Its brace is not a block frame of its own, so the opener is read off the text
    /// before it.</remarks>
    internal static int ChordDiagramTableLevel(string text, int offset)
        => ChordDiagramTableLevel(text, new BlockContextScan(text, offset).Stack);

    private static int ChordDiagramTableLevel(string text, List<OpenBlock> stack)
    {
        if (IsShapeTableOpener(text, stack, stack.Count - 1))
            return 1;
        if (stack.Count > 0 && stack[^1].Frame.Prefix == "section"
            && IsShapeTableOpener(text, stack, stack.Count - 2))
            return 2;
        return 0;
    }

    /// <summary>Whether <c>stack[k]</c> is the shape table's brace: a top-level brace (nothing
    /// open around it) whose last word before it is <c>chordShapes</c>.</summary>
    private static bool IsShapeTableOpener(string text, List<OpenBlock> stack, int k)
    {
        if (k != 0 || stack.Count == 0)
            return false;
        int open = stack[k].OpenIndex;
        int from = Math.Max(0, open - 64);
        return ContextShapeTableKeywordRegex().IsMatch(text[from..open]);
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9_])" + ChordShapesDirective.Keyword + @"\s*$")]
    private static partial Regex ContextShapeTableKeywordRegex();

    /// <summary>True on the name after <c>language</c>: on a line of its own at the top level, or
    /// in a lyrics head at a definition site (a score's row takes no language; a body has a
    /// brace between the caret and <c>lyrics</c>, which the head's words cannot cross).</summary>
    private static bool IsLanguageValueSlot(string text, int offset, List<OpenBlock> stack)
    {
        int end = Math.Min(offset, text.Length);
        int lineStart = end == 0 ? 0 : text.LastIndexOf('\n', end - 1) + 1;
        string line = text[lineStart..end];
        if (stack.Count == 0
            && ContextLanguageLineRegex().IsMatch(line))
            return true;
        return !stack.Exists(o => o.IsScoreOpener || o.Frame.Name == "score" || o.Frame.Prefix == "score")
            && ContextLyricsHeadLanguageRegex().IsMatch(line);
    }

    [GeneratedRegex(@"^[ \t]*language[ \t]+\w*$")]
    private static partial Regex ContextLanguageLineRegex();

    [GeneratedRegex(@"(?:^|[\s{}])lyrics(?:[ \t]+(?:\w+|""[^""]*""(?:[ \t]*,[ \t]*""[^""]*"")*))*?[ \t]+language[ \t]+\w*$")]
    private static partial Regex ContextLyricsHeadLanguageRegex();

    /// <summary>Where a <c>singer "…|</c> the caret is in stands: a lyrics head or row (its track, and
    /// the language it writes), or a part's header (the part); null for anywhere else — a lyric
    /// body's words among them. <c>Quoted</c> is false before any quote (<c>singer |</c>, owner's report
    /// 2026-11-09, session 1196), where a name is still to be written.</summary>
    internal static (string? Track, string? Part, string? Language, string? Gender, bool Quoted)? SingerSlotAt(string text, int offset)
    {
        int end = Math.Clamp(offset, 0, text.Length);
        int lineStart = end == 0 ? 0 : text.LastIndexOf('\n', end - 1) + 1;
        string line = text[lineStart..end];
        var quote = CompiledRegex.Get(@"(?:^|[\s{}])singer[ \t]+(?:(?!(?:male|female|sings|" + SingerLanguages + @")\b)[\p{L}_][\w-]*[ \t]+)?(?:(?:(?<gender>male|female)|(?<lang>" + SingerLanguages + @"))[ \t]+){0,2}(?:""[^""]*|(?<bare>[^\s""{},]*))$").Match(line);
        if (!quote.Success)
            return null;
        bool quoted = !quote.Groups["bare"].Success;
        // Before any quote a `singer` could be a comment's word or a string's.
        if (!quoted && (line.Contains("//", StringComparison.Ordinal) || line[..quote.Index].Count(c => c == '"') % 2 == 1))
            return null;
        string? gender = quote.Groups["gender"].Success ? quote.Groups["gender"].Value : null;
        // At the top level or in a score: `singer [S] sings [NAME] [on PART]`. The words may be
        // written after the caret; with none yet the file's language is the one to offer for.
        var stack = new BlockContextScan(text, offset).Stack;
        if (TakesASingerLine(stack) && line[..quote.Index].Trim().Length == 0)
        {
            int lineEnd = text.IndexOf('\n', end);
            string rest = text[end..(lineEnd < 0 ? text.Length : lineEnd)];
            var sings = ContextSingsTrackRegex().Match(rest);
            bool wrote = ContextSingsWordRegex().IsMatch(rest);
            string? track = sings.Success ? sings.Groups["t"].Value : wrote ? "" : null;
            // `sings on PART` with no name sings what the part names (GetSingerSlot reads it).
            var on = sings.Success ? null : ContextSingsOnPartRegex().Match(rest);
            // The language the line says (`singer alice female japanese ▮`): the voices offered are
            // the ones that sing it, as the gender narrows them (owner's point 2026-11-12).
            return (track, on is { Success: true } ? on.Groups["p"].Value : null, quote.Groups["lang"].Success ? quote.Groups["lang"].Value : null, gender, quoted);
        }
        return null;
    }

    [GeneratedRegex(@"\bsings[ \t]+(?<t>(?!on\b)[^\s{}""]+)")]
    private static partial Regex ContextSingsTrackRegex();

    [GeneratedRegex(@"\bsings\b")]
    private static partial Regex ContextSingsWordRegex();

    [GeneratedRegex(@"\bsings[ \t]+on[ \t]+(?<p>[^\s{}""]+)")]
    private static partial Regex ContextSingsOnPartRegex();

    /// <summary>The language names as a pattern's alternatives: a singer line's head may say one.</summary>
    private static readonly string SingerLanguages = string.Join("|", LilySharp.Core.Music.LyricLanguage.Names);

    /// <summary>Whether a <c>singer</c> line may stand here: the top level, or directly in a score.</summary>
    private static bool TakesASingerLine(List<OpenBlock> stack)
        => stack.Count == 0 || (stack.Count == 1 && (stack[0].IsScoreOpener || stack[0].Frame.Name == "score" || stack[0].Frame.Prefix == "score"));

    /// <summary>What a <c>singer</c> line takes next once its voice is written:
    /// <c>singer male ▮</c> the word <c>sings</c>, <c>… sings ▮</c> the words, <c>… sings w ▮</c>
    /// the <c>on</c>, <c>… on ▮</c> the part. Null anywhere else, and while the voice is still
    /// being written (<see cref="SingerSlotAt"/>'s).</summary>
    private static CompletionContext? SingerLineStepAt(string text, int offset, List<OpenBlock> stack)
    {
        if (!TakesASingerLine(stack))
            return null;
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';
        int end = Math.Clamp(offset, 0, text.Length);
        while (end > 0 && IsWordChar(text[end - 1])) end--;     // a partial word is not a written one
        int lineStart = end == 0 ? 0 : text.LastIndexOf('\n', end - 1) + 1;
        var line = CompiledRegex.Get(
            // The singer's own name may stand first (`singer alice female "…" sings`, 2026-11-12): a word
            // that is neither a gender nor `sings`.
            @"^[ \t]*singer(?<voice>(?:[ \t]+(?!(?:male|female|sings|" + SingerLanguages + @")\b)[\p{L}_][\w-]*)?(?:[ \t]+(?:male|female|" + SingerLanguages + @")){0,2}(?:[ \t]+""[^""]*"")?)(?:[ \t]+(?<on>on)(?:[ \t]+(?<part>[^\s{}""]+))?)?(?:[ \t]+(?<sings>sings)(?:[ \t]+(?<w>[^\s{}""]+))*)?[ \t]+$").Match(text[lineStart..end]);
        if (!line.Success)
            return null;
        // The part first (owner's decision 2026-11-12): `… on ▮` the parts; `… on lead ▮` is the
        // place list's (SingerPlaceItems, which offers `sings` too); `… on lead sings ▮` the words.
        if (line.Groups["on"].Success && !line.Groups["sings"].Success)
            return line.Groups["part"].Success ? null : CompletionContext.AfterSingsTarget;
        if (line.Groups["on"].Success)
            return line.Groups["w"].Captures.Count == 0 ? CompletionContext.AfterSingerSings : null;
        if (!line.Groups["sings"].Success)
            return line.Groups["voice"].Length > 0 ? CompletionContext.AfterSingerVoice : null;
        var words = line.Groups["w"].Captures.Select(c => c.Value).ToList();
        return words switch
        {
            [] => CompletionContext.AfterSingerSings,
            ["on"] or [_, "on"] => CompletionContext.AfterSingsTarget,
            [_] => CompletionContext.AfterSingerWords,
            _ => null,
        };
    }

    /// <summary>The clauses a lyrics head or row has whole before the caret
    /// (<c>lyrics w language english ▮</c>, <c>lyrics w on m ▮</c>), and whether an <c>on</c>
    /// after them waits for its part. Null when no clause is whole — a bare <c>lyrics w ▮</c>
    /// is the general rules' — and on a comment's line.</summary>
    internal static (System.Collections.Generic.IReadOnlySet<string> Written, bool AwaitsSingsTarget)? LyricsHeadAt(string text, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';
        int end = Math.Clamp(offset, 0, text.Length);
        while (end > 0 && IsWordChar(text[end - 1])) end--;     // a partial word is not a written one
        int lineStart = end == 0 ? 0 : text.LastIndexOf('\n', end - 1) + 1;
        string line = text[lineStart..end];
        if (line.Contains("//", StringComparison.Ordinal))
            return null;
        var head = ContextLyricsHeadClausesRegex().Match(line);
        if (!head.Success)
            return null;
        var words = head.Groups["w"].Captures.Select(c => c.Value).ToList();
        bool awaits = words.Count >= 1 && words[^1] == "on";
        if (awaits)
            words.RemoveAt(words.Count - 1);
        var written = new HashSet<string>(StringComparer.Ordinal);
        for (int i = words.Count % 2; i + 1 < words.Count; i += 2)      // the clauses are pairs: an odd word is the track's name
        {
            if (words[i] is not ("on" or LilySharp.Core.Music.LyricLanguage.Keyword))
                return null;
            written.Add(words[i]);
        }
        return written.Count == 0 ? null : (written, awaits);
    }

    [GeneratedRegex(@"(?:^|[\s{}])lyrics(?:@[A-Za-z]+)*(?:[ \t]+(?<w>[^\s{}""]+|""[^""]*""(?:[ \t]*,[ \t]*""[^""]*"")*))*[ \t]+$")]
    private static partial Regex ContextLyricsHeadClausesRegex();

    // A named part (`part rh {`) has `part` one word before the brace; the nameless one
    // (`part {`) has it right before. Until 2026-10-28 only the named form was read, so the
    // nameless part's body got the music completions and no `instrument` (owner's report).
    /// <summary>The tab selectors written after the caret's row's <c>as</c> when the caret
    /// follows one of them (<c>tab bass5 m as 8vb ▮</c>), else null: the words back to the
    /// <c>as</c> must all be selector words, and the word before that <c>as</c>'s row a tab's.</summary>
    internal static List<string>? TabSelectorsWritten(string text, int offset)
        => TabChainAt(text, offset) is { Open: false, Words.Count: > 0 } chain ? chain.Words : null;

    /// <summary>The caret right after a tab's <c>as … removeEmpty</c>, its value still to come
    /// (<c>tab bass as removeEmpty ▮</c>, 2026-11-20).</summary>
    internal static bool TabAwaitsRemoveEmptyValue(string text, int offset)
        => TabChainAt(text, offset) is { Open: true };

    /// <summary>The words of the tab row's <c>as</c> chain before the caret, read forward: the
    /// style and octave words, and <c>removeEmpty</c> for its pair (<c>removeEmpty V</c>) —
    /// <c>Open</c> when the chain ends on <c>removeEmpty</c> with its value missing. Null when
    /// the caret is not in a tab's chain.</summary>
    private static (List<string> Words, bool Open)? TabChainAt(string text, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';
        var back = new List<string>();
        int i = offset;
        while (i > 0 && IsWordChar(text[i - 1])) i--;   // a partial word is not a written one
        while (true)
        {
            while (i > 0 && text[i - 1] is ' ' or '\t') i--;
            int end = i;
            while (i > 0 && IsWordChar(text[i - 1])) i--;
            if (end == i || back.Count > 8)
                return null;
            string w = text[i..end];
            if (w == "as")
                break;
            back.Add(w);
        }
        back.Reverse();
        var words = new List<string>();
        bool open = false;
        for (int k = 0; k < back.Count; k++)
        {
            string w = back[k];
            if (w == "removeEmpty")
            {
                if (k == back.Count - 1) { open = true; words.Add(w); continue; }
                if (!LanguageVocabulary.RemoveEmptyValues.Contains(back[k + 1], StringComparer.Ordinal))
                    return null;
                words.Add(w);
                k++;
                continue;
            }
            if (!LanguageVocabulary.TabStyles.Contains(w) && !LanguageVocabulary.TabOctaves.Contains(w))
                return null;
            words.Add(w);
        }
        return words.Count > 0 && AsSelectorContext(text, i + 3) == CompletionContext.AfterTabDisplayAs ? (words, open) : null;
    }

    /// <summary>The caret right after a chord track's <c>for</c>: <c>chords for ▮</c> or
    /// <c>chords NAME for ▮</c>.</summary>
    private static bool IsChordForSlot(string text, int offset, string prevWord)
        => prevWord == LilySharp.Core.Semantics.ChordTrackPitch.ForWord
           && (SecondWordBeforeCursor(text, offset) == "chords" || ThirdWordBeforeCursor(text, offset) == "chords");

    private static bool IsInsidePartBlock(List<OpenBlock> stack)
        => stack.Count > 0 && (stack[^1].Frame.Prefix == "part" || stack[^1].Frame.Name == "part");

    // ⚠️ A lyrics track is asked for by IsLyricsFrame, never by the keyword alone: the
    // `sings` spelling puts the keyword FOUR words before the brace, out of the frame's
    // reach. See IsLyricsFrame.
    private static bool IsInsideSectionContainer(List<OpenBlock> stack)
        => stack.Count > 0
            && (FrameKeyword(stack[^1].Frame) is "part" or "chords" || IsLyricsFrame(stack[^1].Frame));

    private static bool IsInsideTopLevelLyricsBlock(List<OpenBlock> stack)
        => stack.Count == 1 && IsLyricsFrame(stack[0].Frame);

    /// <summary>
    /// True when <paramref name="offset"/> sits DIRECTLY inside a top-level
    /// <c>chords NAME { }</c> TRACK — the chords frame is the only open one. The sibling of
    /// <see cref="IsInsideTopLevelLyricsBlock"/>: a chords block nested in a section
    /// (<c>section A { chords prog { | } }</c>) is a CELL of symbols, and the track's own
    /// inner <c>section A { | }</c> is one too, so both are excluded — this is the level
    /// that holds the cells.
    /// </summary>
    private static bool IsInsideTopLevelChordsTrack(List<OpenBlock> stack)
        => stack.Count == 1 && FrameKeyword(stack[0].Frame) == "chords";

    /// <summary>A frame opened by a lyrics track: <c>lyrics {</c>, <c>lyrics w {</c> or
    /// <c>lyrics w language english {</c> (<see cref="FrameKeyword"/> reads the clause).
    /// The one reader of "is this frame a lyrics track": a new reader calls THIS.</summary>
    private static bool IsLyricsFrame(BlockFrame f)
        => FrameKeyword(f) == "lyrics";

    /// <summary>
    /// True inside a lyrics BODY at any depth but the top-level track's own: the innermost
    /// frame is a lyrics block nested in something (<c>section A { lyrics w { |</c>), or it
    /// is a <c>section</c> whose enclosing frame is a lyrics track (<c>lyrics w { section A
    /// { |</c>). The one-frame case is the top-level track, which holds sections rather
    /// than syllables and has its own context.
    /// </summary>
    private static bool IsInsideLyricsBody(List<OpenBlock> stack)
    {
        if (stack.Count < 2)
            return false;
        if (IsLyricsFrame(stack[^1].Frame))
            return true;
        return FrameKeyword(stack[^1].Frame) == "section" && IsLyricsFrame(stack[^2].Frame);
    }

    /// <summary>
    /// True when the caret sits in a score HEADER — on a line that opens with <c>score</c>
    /// and a form name and has not reached its <c>{</c>: <c>score |</c>,
    /// <c>score out |</c>, <c>score transpose d |</c>. Line-scoped, like the
    /// override-value scan: a header is one line in every book in the tree.
    /// </summary>
    internal static bool IsScoreHeaderPosition(string text, int offset)
    {
        int lineStart = Math.Min(offset, text.Length);
        while (lineStart > 0 && text[lineStart - 1] != '\n') lineStart--;
        // Everything before the partial word under the caret.
        int end = Math.Min(offset, text.Length);
        while (end > lineStart && (char.IsLetterOrDigit(text[end - 1]) || text[end - 1] is '_' or '-')) end--;
        string line = text[lineStart..end];
        if (line.Contains('{') || line.Contains('}'))
            return false;
        // Tokens: bare words and whole "quoted" strings.
        var tokens = new List<string>();
        for (int i = 0; i < line.Length;)
        {
            char c = line[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            int start = i;
            if (c == '"')
            {
                i++;
                while (i < line.Length && line[i] != '"') i++;
                if (i < line.Length) i++;
            }
            else
            {
                while (i < line.Length && !char.IsWhiteSpace(line[i])) i++;
            }
            tokens.Add(line[start..i]);
        }
        // An option's own value slot (`pitch |`, `transpose |`) is answered by that option's
        // context, not by the header list.
        // `score |` is a header position too: the name is optional (the unnamed score).
        return tokens.Count >= 1 && tokens[0] == "score" && tokens[^1] is not ("pitch" or "transpose");
    }

    private static bool IsInsideTopLevelSectionBody(List<OpenBlock> stack)
        => stack.Count == 1 && FrameKeyword(stack[0].Frame) == "section";

    /// <summary>
    /// Whether the section body opened at <paramref name="openIndex"/> holds at least one
    /// track cell (<c>chords NAME { … }</c> / <c>lyrics NAME { … }</c>) and, at its own level,
    /// nothing else but section directives (<c>key d major</c>, <c>partial 4</c> — each to its
    /// line's end). The whole body is read, to its closing brace, the word being typed at
    /// <paramref name="offset"/> left out. A note, a bar line or any other word there is a
    /// single voice's music, and the answer is no.
    /// </summary>
    internal static bool SectionHoldsTrackCellsOnly(string text, int openIndex, int offset)
    {
        int typedFrom = offset;
        while (typedFrom > 0 && (char.IsLetterOrDigit(text[typedFrom - 1]) || text[typedFrom - 1] == '_')) typedFrom--;
        bool sawTrack = false, nameNext = false;
        int depth = 0;
        for (int i = openIndex + 1; i < text.Length; i++)
        {
            if (i == typedFrom && typedFrom < offset) { i = offset - 1; continue; }
            char c = text[i];
            if (char.IsWhiteSpace(c)) continue;
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + 1;
                continue;
            }
            if (c == '"')
            {
                for (i++; i < text.Length && text[i] != '"'; i++)
                    if (text[i] == '\\') i++;
                if (depth == 0) return false;
                continue;
            }
            if (c == '{') { depth++; nameNext = false; continue; }
            if (c == '}')
            {
                if (depth == 0) break;      // the section's own close
                depth--;
                continue;
            }
            if (depth > 0) continue;
            if (!char.IsLetter(c)) return false;
            int from = i;
            while (i + 1 < text.Length && (char.IsLetterOrDigit(text[i + 1]) || text[i + 1] is '_' or '-')) i++;
            string word = text[from..(i + 1)];
            if (nameNext) { nameNext = false; continue; }
            if (word is "chords" or "lyrics") { sawTrack = true; nameNext = true; continue; }
            if (LanguageVocabulary.SectionSettings.Contains(word))
            {
                while (i + 1 < text.Length && text[i + 1] != '\n' && text[i + 1] != '{' && text[i + 1] != '}') i++;
                continue;
            }
            return false;
        }
        return sawTrack;
    }

    private static bool IsInsideScoreBlock(List<OpenBlock> stack)
        => stack.Count > 0 && stack[^1].IsScoreOpener;

    internal enum CompletionContext
    {
        Unknown,
        /// <summary><c>layout { Stem.thickness |</c> — a key that takes a NUMBER: nothing to
        /// list (the key's completion already inserted its default as the placeholder).</summary>
        AfterLayoutNumberKey,
        TopLevel,
        MusicBlock,
        FormBlock,
        PartBlock,
        LyricsBlock,
        SectionBlock,
        AfterSection,
        AfterClef,
        AfterKey,
        AfterKeyTonic,
        AfterOctave,
        AfterOverride,
        AfterOverrideValue,
        AfterRevert,
        AfterTempo,
        /// <summary><c>tempo 100 |</c> / <c>tempo "Allegro" 4 = 132|</c> — the run has its bpm
        /// and no feel word yet, so a feel word (<c>swing</c>, <c>shuffle</c>) may follow.</summary>
        AfterTempoBpm,
        /// <summary><c>tempo 100 swing |</c> — the run ends in its feel word, so the swung
        /// note value (<c>8</c>, <c>16</c>) may follow.</summary>
        AfterTempoFeel,
        AfterTime,
        AfterPartial,
        AfterTitleText,
        AfterFontName,
        AfterFontKeyword,
        FontBlock,
        AfterFontRoleKey,
        /// <summary><c>fonts { chord as |</c> — the two generic families.</summary>
        AfterFontAs,
        /// <summary><c>fonts { mark step |</c> / <c>size |</c> — a number belongs, which no list serves.</summary>
        AfterFontNumber,
        /// <summary>Inside an entry that already has its key (<c>fonts { mark "X" |</c>,
        /// <c>fonts { mark step +1 |</c>): the attributes that may still follow, and the
        /// keys that would open the next entry.</summary>
        FontEntryOpen,
        AfterPaperKeyword,
        PaperBlock,
        PaperSpecBlock,
        AfterFontsBlockRef,
        AfterPaperBlockRef,
        AfterPaperSizeName,
        AfterPaperSizeNameQuoted,
        /// <summary><c>layout |</c> at the top level — the block forms.</summary>
        AfterLayoutKeyword,
        /// <summary>Inside <c>layout { … }</c> — the keys (<c>marks</c>, <c>barNumbers</c>).</summary>
        LayoutBlock,
        /// <summary><c>score { layout |</c> — the declared block names.</summary>
        AfterLayoutBlockRef,
        /// <summary><c>layout { markTempo |</c> — the two arrangements.</summary>
        AfterLayoutMarks,
        /// <summary><c>layout { barNumbers |</c> — the three policies.</summary>
        AfterLayoutBarNumbers,
        /// <summary><c>layout { accidentals |</c> — the accidental styles.</summary>
        AfterLayoutAccidentals,
        /// <summary><c>layout { sectionLabels |</c> — boxed / plain / none.</summary>
        AfterLayoutSectionLabels,
        /// <summary><c>layout { sectionLabelAlign |</c> — center / left.</summary>
        AfterLayoutSectionLabelAlign,
        /// <summary><c>layout { partCombineText |</c> — true / false.</summary>
        AfterLayoutPartCombineText,
        /// <summary><c>layout { chordQualities |</c> — words / symbols.</summary>
        AfterLayoutChordQualities,
        /// <summary><c>layout { minorChords |</c> — upper / lower.</summary>
        AfterLayoutMinorChords,
        /// <summary><c>layout { ottavaLine |</c> — dashed / wave.</summary>
        AfterLayoutOttavaLine,
        /// <summary><c>layout { restStyle |</c> — default / classical / z.</summary>
        AfterLayoutRestStyle,
        /// <summary><c>layout { headStyle |</c> — default / old.</summary>
        AfterLayoutHeadStyle,
        /// <summary><c>layout { clefStyle |</c> — default / old.</summary>
        AfterLayoutClefStyle,
        /// <summary><c>layout { tremoloBeams |</c> — gapped / joined.</summary>
        AfterLayoutTremoloBeams,
        /// <summary><c>layout { chordDiagrams |</c> — written / none / all.</summary>
        AfterLayoutChordDiagrams,
        /// <summary><c>layout { chordTuning |</c> — the tuning words.</summary>
        AfterLayoutChordTuning,
        /// <summary>The top-level <c>capo |</c> — the frets, ranked (CapoAdvisor).</summary>
        AfterCapo,
        /// <summary>The top-level <c>mix |</c> — the block forms (Semantics.MixPlanReader).</summary>
        AfterMixKeyword,
        /// <summary><c>score { mix |</c> — the file's named mixes, and a block of rows.</summary>
        AfterMixBlockRef,
        /// <summary>Inside <c>mix { | }</c> — a row's next word: its settings, or the next line.</summary>
        MixBlock,
        /// <summary><c>mix { melody volume |</c> — levels in dB.</summary>
        AfterMixVolume,
        /// <summary><c>mix { melody pan |</c> — places between the speakers.</summary>
        AfterMixPan,
        /// <summary><c>mix { voice |</c> — the parts.</summary>
        AfterMixVoice,
        /// <summary><c>mix { chords |</c> — the chord tracks.</summary>
        AfterMixChords,
        /// <summary><c>language |</c> — the language names (<c>Music.LyricLanguage</c>).</summary>
        AfterLanguage,
        /// <summary><c>singer "|"</c> — nothing from here: the extension lists the installed voices.</summary>
        AfterSinger,
        /// <summary><c>singer male |</c> or <c>singer "a/b" |</c> — the word <c>sings</c>.</summary>
        AfterSingerVoice,
        /// <summary><c>singer … sings |</c> — the file's lyrics, and <c>on</c> for its unnamed words.</summary>
        AfterSingerSings,
        AfterPartLyrics,
        /// <summary><c>singer … sings w |</c> — <c>on</c>.</summary>
        AfterSingerWords,
        /// <summary>Inside the top-level <c>chordShapes { | }</c> (or a <c>section</c> of it) — the
        /// chord names an entry starts with, and <c>section</c> at the table's own level.</summary>
        ChordDiagramTable,
        /// <summary><c>chordShapes { section |</c> — the file's section names.</summary>
        ChordDiagramTableSection,
        /// <summary><c>layout { chordNames |</c> — shape / sounding / both.</summary>
        AfterLayoutChordNames,
        /// <summary><c>layout { chordList |</c> — none / center / left.</summary>
        AfterLayoutChordList,
        /// <summary><c>layout { compressRests |</c> — false / true.</summary>
        AfterLayoutCompressRests,
        /// <summary><c>layout { voltaBracket |</c> — all / line / a number of bars.</summary>
        AfterLayoutVoltaBracket,
        /// <summary><c>[1. B C]@voltaBracket(|</c> — all / line / a number of bars.</summary>
        InVoltaBracketAnnotation,
        /// <summary><c>[1. B C]@|</c> — the one annotation an ending takes.</summary>
        AfterEndingAt,
        ScoreBlock,
        StaffGroupBlock,
        AfterStaffRef,
        AfterChordsRef,
        /// <summary><c>strokes |</c> in a score — the strokes parts the document declares
        /// (owner's request 2026-11-01).</summary>
        AfterStrokesRef,
        /// <summary><c>chords NAME plays |</c> on a score row — the strokes part the row plays.</summary>
        AfterPlaysTarget,
        AfterLyricsRef,
        AfterLyricsName,
        AfterLyricsTrackName,
        AfterSingsTarget,
        AfterChordAttachName,
        AfterStaffAttachName,
        AfterGroupStaffAttachName,
        AfterLyricsRowAttachName,
        AfterGroupLyricsRowAttachName,
        AfterStaffLinesAs,
        AfterStaffLinesValue,
        /// <summary><c>staff m as lines 1 |</c> — a selector is complete and the chain may
        /// continue (<c>{ StaffSelector }</c>, sharing the one <c>as</c>) or the row may end.
        /// So: the selectors NOT yet written, bare, then the score's continuations.</summary>
        AfterStaffSelectorChain,
        /// <summary>The same position inside a staff group, whose continuations are the
        /// group's narrow pair rather than the score-wide list (LYS6011).</summary>
        AfterGroupStaffSelectorChain,
        AfterChordDisplayAs,
        AfterTabDisplayAs,
        /// <summary><c>tab bass5 m as 8vb ▮</c> — the selector kind not yet written (the style,
        /// the octave), bare, then the score's continuations.</summary>
        AfterTabSelectorChain,
        /// <summary><c>chords NAME ▮</c> at a definition site — the <c>for PART</c> pair
        /// (whose letters the track is typed in, Semantics.ChordTrackPitch).</summary>
        AfterChordsTrackName,
        /// <summary><c>chords [NAME] for ▮</c>, a definition or a score row — the part names.</summary>
        AfterChordForTarget,
        AfterInstrument,
        /// <summary><c>midiInstrument "|"</c>, <c>midiInstrument "ele|"</c> or
        /// <c>midiInstrument |</c> in a part header — the 128 General MIDI names.</summary>
        AfterMidiInstrument,
        /// <summary><c>sound "|"</c> in a part header: the VST3 sounds are Suonatore's, which lists them (owner's request
        /// 2026-12-01) — the server offers nothing there, not the property list.</summary>
        AfterSound,
        /// <summary><c>tuning |</c> in a part header — the tuning words.</summary>
        AfterTuning,
        /// <summary><c>transposition |</c> in a part header — the four octave markers.</summary>
        AfterTransposition,
        /// <summary><c>beaming |</c> in a part header — <c>syllabic</c> (2026-11-13).</summary>
        AfterBeaming,
        AfterRemoveEmpty,
        /// <summary><c>pitch |</c> where it says how notes are TYPED (top level, part header):
        /// written | concert.</summary>
        AfterPitch,
        /// <summary><c>pitch |</c> where it says how a page PRINTS (score header, a staff's
        /// <c>as pitch</c>): transposed | concert.</summary>
        AfterPagePitch,
        /// <summary><c>marks |</c> — its two arrangements (stacked / beside), at the top
        /// level and inside a score body.</summary>
        AfterMarks,
        AfterRepeat,
        /// <summary><c>tuplet 3/2 |</c>, <c>tuplet 3/2 ba|</c> — the slot for how the tuplet looks: <c>bare</c>.</summary>
        AfterTupletRatio,
        AfterAt,
        /// <summary><c>@!|</c>, <c>@!ri|</c> — the end of a span: the names <c>@!</c> takes.</summary>
        AfterAtBang,
        AfterBackslash,
        /// <summary><c>check |</c> at the top level: the checks (Semantics.CheckPragma).</summary>
        AfterCheck,
        /// <summary><c>check voiceLeading s |</c>: the parts not named yet.</summary>
        AfterCheckArguments,
        AfterArticulationPlacement,
        /// <summary><c>@todo("…")|</c>, <c>@todo("…").|</c>, <c>@todo("…").d|</c> — the
        /// placement after a value annotation's argument (<c>@text</c>, <c>@diagram</c>,
        /// <c>@todo</c>: <see cref="LanguageVocabulary.AnnotationTakesPlacementAfterArgument"/>).</summary>
        AfterValueAnnotationPlacement,
        /// <summary><c>score NAME |</c> — before the brace: the header's options (a quoted
        /// basename, <c>transpose</c>, <c>pitch</c>) and the body's braces.</summary>
        AfterScoreHeader,
        /// <summary><c>form |</c> in a score — the top-level form it plays, which must already
        /// be declared (LYS1018 otherwise).</summary>
        AfterScoreForm,
        /// <summary><c>transpose |</c> — the target pitch: the letters from c up and down, each
        /// with its interval (owner's request 2026-10-26).</summary>
        AfterTransposePitch,
        /// <summary><c>tab |</c> in a score: the declared parts, and the tunings that may
        /// stand before one (<c>tab bass5 melody</c>).</summary>
        AfterTabRef,
        /// <summary><c>tab TUNING |</c>: a tuning was written, so the part name comes next
        /// (or, the word being a legal part name itself — <c>bass</c> is both — the style
        /// selector).</summary>
        AfterTabTuningRef,
        /// <summary><c>tab NAME |</c> / <c>tab TUNING NAME |</c>: after the part name, the
        /// <c>as numbers|full</c> style selector, then the score's continuations — the tab
        /// sibling of <see cref="AfterStaffAttachName"/>.</summary>
        AfterTabAttachName,
        /// <summary><c>staff CLEF |</c> / <c>ossia CLEF |</c>: a clef was written, so the
        /// part name comes next (or, the word being a legal part name itself, the
        /// selectors).</summary>
        AfterStaffClefRef,
        /// <summary><c>condensedStaff ▮</c> / <c>combinedStaff ▮</c> before its brace: the clefs
        /// it may take, and the brace with no clef.</summary>
        AfterOneStaffKeyword,
        /// <summary>Inside <c>condensedStaff { }</c> / <c>combinedStaff { }</c>: bare part
        /// names and nothing else (a clef or a <c>staff</c> item is LYS6004 / LYS6006).</summary>
        BarePartNameList,
        /// <summary>Inside a lyrics BODY — a by-section <c>lyrics NAME { | }</c> cell or a
        /// by-part track's inner <c>section A { | }</c>: syllables are typed, and the one
        /// construct worth completing is the verse <c>verse N { … }</c>.</summary>
        LyricsBody,
        /// <summary>Directly inside a top-level <c>chords NAME { | }</c> TRACK — the level
        /// that holds <c>section NAME { … }</c> cells, the chords dual of
        /// <see cref="LyricsBlock"/>. Which list fits depends on the FORM the document is
        /// written in, which the vocabulary layer reads (GetChordsTrackCompletions): a
        /// sectioned or by-part track takes the cells, a flat lead-sheet track takes the
        /// chord entries it has always taken.</summary>
        ChordsTrackBody
    }

    /// <summary>
    /// The last KEY written in the enclosing <c>fonts { … }</c> block before
    /// <paramref name="offset"/> — the entry the caret is still inside — or null when no
    /// key has been written yet. Quoted faces are skipped whole; a word that is not a key
    /// (an attribute, a number) leaves the last key standing.
    /// </summary>
    internal static string? LastFontKeyBefore(string text, int offset)
    {
        // Back to the block's `{` — a fonts block nests nothing, so the nearest unquoted
        // `{` before the caret is its own.
        int open = offset - 1;
        bool inString = false;
        for (; open >= 0; open--)
        {
            char c = text[open];
            if (c == '"') inString = !inString;
            else if (c == '{' && !inString) break;
        }
        if (open < 0)
            return null;
        string? lastKey = null;
        int i = open + 1;
        while (i < offset)
        {
            char c = text[i];
            if (c == '"')
            {
                int close = text.IndexOf('"', i + 1);
                if (close < 0 || close >= offset) break;
                i = close + 1;
                continue;
            }
            if (char.IsLetter(c))
            {
                int start = i;
                while (i < offset && (char.IsLetterOrDigit(text[i]) || text[i] == '_' || text[i] == '-')) i++;
                // A partial word under the caret is what is being typed, not a key written.
                if (i >= offset) break;
                string word = text[start..i];
                if (TextRoles.TryParseKey(word, out _, out _, out _))
                    lastKey = word;
                continue;
            }
            i++;
        }
        return lastKey;
    }

    /// <summary><see cref="WordBeforeCursor"/> with a dot counted as part of the word — the
    /// layout block's grob keys (<c>Stem.thickness</c>).</summary>
    internal static string DottedWordBeforeCursor(string text, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.';
        int i = offset;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // skip the partial word
        while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--; // skip whitespace
        int end = i;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // the preceding word
        return text.Substring(i, end - i);
    }

    /// <summary>
    /// The whole word immediately before the partial word being typed at
    /// <paramref name="offset"/> (skipping the current word and any whitespace),
    /// e.g. "clef" in <c>clef tr|</c> or <c>clef |</c>. Empty if none. Hyphen counts
    /// as a word character: instrument presets are hyphenated (piano-right,
    /// piano-left), and the scan must not truncate at the hyphen — in
    /// <c>instrument piano-|</c> the partial word is "piano-", and the preceding
    /// word must still come out as "instrument".
    /// </summary>
    internal static string WordBeforeCursor(string text, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';
        int i = offset;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // skip the partial word
        while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--; // skip whitespace
        int end = i;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // the preceding word
        return text.Substring(i, end - i);
    }

    /// <summary>
    /// The caret stands where <c>tuplet N/M</c> takes its appearance word: after the ratio and a
    /// gap, on nothing or on a beginning of <c>bare</c>. Any other word there is not ours, and
    /// <c>tuplet 3/2 bare |</c> is past the slot — the word before the caret is no longer the ratio.
    /// </summary>
    internal static bool IsAfterTupletRatio(string text, int offset)
    {
        int i = offset;
        while (i > 0 && char.IsLetter(text[i - 1])) i--;
        if (!TupletExpressionSyntax.BareWord.StartsWith(text[i..offset], StringComparison.Ordinal))
            return false;
        bool Gap()
        {
            int from = i;
            while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
            return i < from;
        }
        bool Number()
        {
            int from = i;
            while (i > 0 && char.IsAsciiDigit(text[i - 1])) i--;
            return i < from;
        }
        if (!Gap() || !Number())
            return false;
        Gap();
        if (i == 0 || text[i - 1] != '/')
            return false;
        i--;
        Gap();
        if (!Number() || !Gap())
            return false;
        const string Keyword = "tuplet";
        return i >= Keyword.Length
            && string.CompareOrdinal(text, i - Keyword.Length, Keyword, 0, Keyword.Length) == 0
            && (i == Keyword.Length || !(char.IsLetterOrDigit(text[i - Keyword.Length - 1]) || text[i - Keyword.Length - 1] is '_' or '-'))
            && CodeMask(text, offset)[i - Keyword.Length];
    }

    /// <summary>The expressions glued to a <c>lyrics</c> keyword (<c>@whisper@dark</c> in
    /// <c>lyrics@whisper@dark words {</c>).</summary>
    [GeneratedRegex(@"(?<=(?<![\w-])lyrics)(?:@[A-Za-z]+)+")]
    private static partial Regex TrackExpressionsRegex();

    /// <summary><paramref name="text"/> with every track block's expressions blanked out, each
    /// character a space, so no offset moves.</summary>
    internal static string WithoutTrackExpressions(string text)
        => text.Contains("lyrics@", StringComparison.Ordinal)
            ? TrackExpressionsRegex().Replace(text, m => new string(' ', m.Length))
            : text;

    /// <summary>True when the caret stands in the expressions of a <c>lyrics</c> keyword —
    /// <c>lyrics@▮</c>, <c>lyrics@whisper@da▮</c>.</summary>
    internal static bool IsInTrackExpressions(string text, int offset)
    {
        int i = Math.Min(offset, text.Length);
        while (i > 0 && (char.IsAsciiLetter(text[i - 1]) || text[i - 1] == '@'))
            i--;
        // The run back from the caret is `lyrics@…`: the keyword, then at least one '@'.
        const string keyword = "lyrics";
        return text.AsSpan(i, Math.Min(offset, text.Length) - i).StartsWith(keyword + "@", StringComparison.Ordinal)
            && (i == 0 || !(char.IsLetterOrDigit(text[i - 1]) || text[i - 1] is '_' or '-'));
    }

    /// <param name="tempoFeel">False to skip the <see cref="CompletionContext.AfterTempoBpm"/>
    /// arm and get the context the position has for everything else — how completion learns
    /// whether a mid-music <c>tempo 96 |</c> should also offer the notes that may follow it.</param>
    internal static CompletionContext GetCompletionContext(string text, int offset, bool tempoFeel = true)
    {
        if (offset == 0)
            return CompletionContext.TopLevel;

        // A track block's expressions glued to its keyword (`lyrics@whisper@▮`; owner's decision
        // 2026-12-01): the expressions, answered as the lyrics body answers an '@' (IsAfterLyricAt).
        // Everywhere else they are blanked out, width for width, so `lyrics@whisper words {` reads
        // as `lyrics words {` to every head and frame reader below.
        if (IsInTrackExpressions(text, offset))
            return CompletionContext.LyricsBody;
        text = WithoutTrackExpressions(text);

        // The ONE block-context scan of this request (lazy — see BlockContextScan).
        // Every IsInside* judgement below reads this shared stack instead of
        // re-scanning [0, offset) on its own.
        var scan = new BlockContextScan(text, offset);

        // The language's name: the file's `language |` and a lyrics head's (`lyrics en language |`).
        if (IsLanguageValueSlot(text, offset, scan.Stack))
            return CompletionContext.AfterLanguage;

        // A `singer`'s name: the voices are the editor's to list (lilysharp/singerSlot). After a bare
        // `singer male ` the name is optional, so the clauses that may follow are still offered below.
        if (SingerSlotAt(text, offset) is { } singerSlot && (singerSlot.Quoted || singerSlot.Gender == null))
            return CompletionContext.AfterSinger;

        // The rest of a `singer` line: `sings`, the words, `on`, the part.
        if (SingerLineStepAt(text, offset, scan.Stack) is { } singerStep)
            return singerStep;

        // `part sop { lyrics ▮ }`: the words the part names (docs/lyrics-singer-design.md §10).
        if (IsInsidePartBlock(scan.Stack) && !IsInsideStringLiteral(text, offset)
            && ContextPartLyricsWordRegex().IsMatch(text[..Math.Clamp(offset, 0, text.Length)]))
            return CompletionContext.AfterPartLyrics;

        // A lyrics head after a whole clause: the clauses not written yet (a body's words are
        // in a lyrics frame, a title's in a string).
        if (LyricsHeadAt(text, offset) is { } lyricsHead
            && !IsInsideStringLiteral(text, offset)
            && !(scan.Stack.Count > 0 && IsLyricsFrame(scan.Stack[^1].Frame)))
        {
            if (lyricsHead.AwaitsSingsTarget)
                return CompletionContext.AfterSingsTarget;
            if (!scan.Stack.Exists(o => o.IsScoreOpener || o.Frame.Name == "score" || o.Frame.Prefix == "score"))
                return CompletionContext.AfterLyricsTrackName;
            return IsStaffGroupKeyword(scan.Stack[^1].Frame.Name)
                ? CompletionContext.AfterGroupLyricsRowAttachName
                : CompletionContext.AfterLyricsRowAttachName;
        }

        // Right after a complete articulation name or its '.', offer the .up/.down
        // placement qualifier — '@fermata|', '@fermata.|', '@fermata.d|'. Checked
        // against the char immediately before the cursor (no whitespace skip) so a
        // trailing space means the user has moved on to the next note.
        if (IsArticulationPlacementContext(text, offset))
            return CompletionContext.AfterArticulationPlacement;
        // The same qualifier after a value annotation's closing paren — `@todo("memo")|`,
        // `@todo("memo").d|` (owner's request 2026-10-11: `.down` had to be typed by hand).
        if (ValueAnnotationBeforePlacement(text, offset) is not null)
            return CompletionContext.AfterValueAnnotationPlacement;

        // Look back for context clues
        int i = offset - 1;
        while (i >= 0 && char.IsWhiteSpace(text[i]))
            i--;

        // A form ending's own annotation (owner's design 2026-09-28): `[1. B C]@|` offers the
        // one name an ending takes, `@voltaBracket(|` its values. Asked before the generic
        // '@' arms, which would offer a note's annotations there.
        if (AnnotationArgumentName(text, offset) == VoltaBracketLength.Key)
            return CompletionContext.InVoltaBracketAnnotation;
        if (i >= 0)
        {
            int atSign = i;
            while (atSign >= 0 && char.IsLetter(text[atSign]))
                atSign--;
            if (atSign > 0 && text[atSign] == '@' && text[atSign - 1] == ']'
                && scan.Stack.Count > 0 && (scan.Stack[^1].Frame.Prefix == "form" || scan.Stack[^1].Frame.Name == "form"))
                return CompletionContext.AfterEndingAt;
        }

        // An '@' glued to a syllable or a verse's number in a lyrics body is an expression's
        // (`ゆ@breathy`, `verse 2@whisper`; Cantoria's request 4), not a note's annotation: the
        // body's own context answers it (GetLyricExpressionCompletions).
        if (IsAfterLyricAt(text, offset) && IsInsideLyricsBody(scan.Stack) && !IsInsideStringLiteral(text, offset))
            return CompletionContext.LyricsBody;

        if (i >= 0)
        {
            if (text[i] == '@')
                return CompletionContext.AfterAt;
            if (text[i] == '!' && i > 0 && text[i - 1] == '@')
                return CompletionContext.AfterAtBang;
            if (text[i] == '\\')
                return CompletionContext.AfterBackslash;

            // A partial name already typed after the trigger — '@acc', '\stac' —
            // must keep offering the list (the editor then filters it to 'accent'
            // etc.). Skip the partial word back to the trigger and re-check;
            // otherwise the context was lost the moment the first letter was typed.
            int at = i;
            while (at >= 0 && (char.IsLetterOrDigit(text[at]) || text[at] == '-'))
                at--;
            if (at >= 0)
            {
                if (text[at] == '@')
                    return CompletionContext.AfterAt;
                if (text[at] == '!' && at > 0 && text[at - 1] == '@')
                    return CompletionContext.AfterAtBang;
                if (text[at] == '\\')
                    return CompletionContext.AfterBackslash;
            }
        }

        // Right after the `clef` keyword (in a header or mid-music), only the clef
        // names are valid — offer those alone, not notes/keywords.
        var prevWord = WordBeforeCursor(text, offset);

        // Inside the chordShapes table: chord names (and `section`), or after `section` the
        // section names. Ahead of every word arm below — the table's words are chord names and
        // shapes, never a keyword — and of the section-block fallthroughs its `section A {`
        // would otherwise reach.
        if (ChordDiagramTableLevel(text, scan.Stack) is int tableLevel and > 0)
            return tableLevel == 1 && prevWord == "section"
                ? CompletionContext.ChordDiagramTableSection
                : CompletionContext.ChordDiagramTable;

        // A mix's rows, and the forms after its word (`mix |`): lines, settings and levels —
        // ahead of the word arms for the reason the shape table is (a part may be named `key`).
        if (MixContextAt(text, offset, scan.Stack, prevWord) is { } mixContext)
            return mixContext;

        if (prevWord == "clef")
            return CompletionContext.AfterClef;

        // `key |` → tonic pitches; `key a |` → only the modes are valid
        // (major/minor/dorian/…), not lyrics/tempo/every keyword.
        if (prevWord == "key")
            return CompletionContext.AfterKey;

        // `octave |` → only its two modes (a bare number re-anchor is typed,
        // not completed).
        // ⚠️ NOT inside a part header. There `octave` is a different production that takes a
        // number, and since 2026-08-19 SymbolCaseValidator refuses the two mode words in that
        // position — so offering them there is offering an error. They were legal-looking for
        // a long time because GRAMMAR.md listed them as part-property alternatives; a part
        // header ignored them outright (measured, MIDI byte-identical to no octave at all).
        // ⚠️ NOR inside a SCORE body. `octave` there is the bare MIDI-only row's option
        // (ParseMidiPartRender), which takes a NUMBER — so the two mode words were being
        // offered in the one position that cannot read them. Measured 2026-09-12: the popup
        // answered `n octave |` with `absolute|relative`, and the row's value slot is served
        // below (AfterMidiRowOptionValue) instead.
        if (prevWord == "octave"
            && !IsInsidePartBlock(scan.Stack)
            && !IsInsideScoreBlock(scan.Stack))
            return CompletionContext.AfterOctave;

        // Inside `fonts { … }` the body binds text ROLES to faces, so it is intercepted
        // before every fallthrough below.
        //
        // ⚠️ Without this the block reached the MusicBlock fallthrough at the end of this
        // method — the '{' is a brace like any other — and the popup offered PITCHES AND
        // ARTICULATIONS at every caret a writer reaches while filling one in. Measured
        // 2026-08-18, all twelve carets from `fonts {` to `fonts { serif "Georgia"  sans "|`.
        // The one-liner had two dedicated contexts and the block had none, which is most of
        // why the block read as the harder form to write.
        // ⚠️ AHEAD OF THE VALUE SWITCH BELOW, because four of its words are also role keys:
        // `fonts { title |` / `composer` / `subtitle` / `poet` read as the metadata keyword and
        // offered a quoted title, and `fonts { tempo |` offered metronome marks, instead of
        // the key's face and attributes (2026-09-26).
        if (IsInsideFontBlock(scan.Stack))
        {
            // A quoted value: the same 188-face list the one-liner's string offers. The
            // owning keyword here is the ROLE KEY (`serif`), not `font`, so the switch
            // below could never have reached it.
            if (IsInsideStringLiteral(text, offset))
                return CompletionContext.AfterFontName;
            // `fonts { serif |` — a bound key takes quoted faces, and a role or group may
            // also take the attributes (`chord as sans`, `mark step +1 bold`).
            if (TextRoles.TryParseKey(prevWord, out _, out _, out _))
                return CompletionContext.AfterFontRoleKey;
            // `… as |` — the generic family the key follows.
            if (prevWord.Equals("as", StringComparison.Ordinal))
                return CompletionContext.AfterFontAs;
            // `… step |` / `… size |` — a number, which no list can offer.
            if (prevWord.Equals("step", StringComparison.Ordinal)
                || prevWord.Equals("size", StringComparison.Ordinal))
                return CompletionContext.AfterFontNumber;
            // After a face or an attribute of an OPEN entry (`mark "X" |`, `mark bold |`)
            // the entry may continue with another attribute or the next key may begin —
            // unless the open entry is a generic family, which takes faces alone.
            if (LastFontKeyBefore(text, offset) is { } openKey
                && !(TextRoles.TryParseKey(openKey, out _, out _, out var fam) && fam != null))
                return CompletionContext.FontEntryOpen;
            // Anywhere else in the block a KEY is what belongs.
            return CompletionContext.FontBlock;
        }

        // Value positions after the metadata/meter keywords: only their own
        // value forms fit there, not the keyword list. Guarded against string
        // interiors so a title like "tempo di valse" is not hijacked.
        if (!IsInsideStringLiteral(text, offset))
        {
            // `tempo 100 |` (or with the caret still on the 100): the feel words may follow
            // the bpm. Until 2026-09-26 the number ended every value context and Ctrl+Space
            // there offered nothing a tempo can take.
            if (tempoFeel && TempoBpmBeforeCaret(text, offset) is not null)
                return CompletionContext.AfterTempoBpm;
            // `tempo 100 swing |`: the swung note value may follow the feel word.
            if (tempoFeel && TempoFeelBeforeCaret(text, offset) is not null)
                return CompletionContext.AfterTempoFeel;
            switch (prevWord)
            {
                case "tempo": return CompletionContext.AfterTempo;
                case "time": return CompletionContext.AfterTime;
                case "partial": return CompletionContext.AfterPartial;
                case "title" or "composer" or "subtitle" or "poet" or "arranger" or "copyright": return CompletionContext.AfterTitleText;
                // `fonts |` with no block yet: offer the block forms — except inside a
                // score, where the item is a REFERENCE and the declared names fit.
                case "fonts":
                    return IsInsideScoreBlock(scan.Stack)
                        ? CompletionContext.AfterFontsBlockRef
                        : CompletionContext.AfterFontKeyword;
                // `paper |` with no block yet: same motion.
                case "paper":
                    return IsInsideScoreBlock(scan.Stack)
                        ? CompletionContext.AfterPaperBlockRef
                        : CompletionContext.AfterPaperKeyword;
                // `layout |` with no block yet: same motion, the third block of the shape.
                case "layout":
                    return IsInsideScoreBlock(scan.Stack)
                        ? CompletionContext.AfterLayoutBlockRef
                        : CompletionContext.AfterLayoutKeyword;
                // `override |` (and `once override |`, whose previous word is also
                // `override`): offer the grob properties that actually affect the
                // rendered output as `Grob.property = value` fill-ins.
                case "override": return CompletionContext.AfterOverride;
                // `revert |`: the same targets, without a value (revert Grob.property).
                case "revert": return CompletionContext.AfterRevert;
                // `transpose |` — at the top level, in a part header and on a score header
                // alike a PITCH follows (`transpose bes,`): the targets from c, up and down
                // (owner's request 2026-10-26; until then an empty list, which only kept the
                // popup from proposing the position's keywords there).
                case "transpose": return CompletionContext.AfterTransposePitch;
            }

            // `override [once] Grob.property = |` → the values that fit the property
            // (colours for .color, true/false for .transparent). prevWord here is empty
            // (the char before the caret is '='), so this is a separate check.
            if (OverrideValueProperty(text, offset) is not null)
                return CompletionContext.AfterOverrideValue;
        }

        // Inside `paper { … }` a KEY is what belongs (a length value is a number, which
        // no list serves); inside a nested spacing block, its four sub-keys; inside the
        // one quoted value — `size "…"` — the paper-size names. Intercepted before the
        // fallthroughs for the reason the fonts block is: without this the popup offers
        // pitches and articulations at every caret inside the block.
        if (IsInsidePaperBlock(scan.Stack, out bool inSpacingBlock))
        {
            // `size |` — the size names, bare (the canonical spelling); and inside
            // `size "…"` — the same names, for the quoted escape that carries a space.
            if (IsInsideStringLiteral(text, offset))
            {
                if (KeywordBeforeCurrentString(text, offset) == "size")
                    return CompletionContext.AfterPaperSizeNameQuoted;
            }
            else if (prevWord == "size")
            {
                return CompletionContext.AfterPaperSizeName;
            }
            return inSpacingBlock ? CompletionContext.PaperSpecBlock : CompletionContext.PaperBlock;
        }

        // Inside `layout { … }` a KEY is what belongs, and after a key its own words
        // (Semantics.MarkArrangement, Semantics.BarNumberPolicy): the two-key block has no
        // nested level and no quoted value. Intercepted before the fallthroughs for the
        // reason the fonts and paper blocks are: without this the popup offers pitches and
        // articulations at every caret inside the block.
        if (IsInsideLayoutBlock(scan.Stack) && !IsInsideStringLiteral(text, offset))
        {
            // Keys are case-sensitive (owner's decision 2026-09-27).
            if (prevWord.Equals(MarkArrangement.Property, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutMarks;
            if (prevWord.Equals(BarNumberPolicy.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutBarNumbers;
            if (prevWord.Equals(AccidentalStyles.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutAccidentals;
            if (prevWord.Equals(SectionLabels.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutSectionLabels;
            if (prevWord.Equals(SectionLabelAligns.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutSectionLabelAlign;
            if (prevWord.Equals(PartCombineTexts.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutPartCombineText;
            if (prevWord.Equals(ChordQualityStyles.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutChordQualities;
            if (prevWord.Equals(MinorChords.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutMinorChords;
            if (prevWord.Equals(OttavaLineKey.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutOttavaLine;
            if (prevWord.Equals(RestStyleKey.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutRestStyle;
            if (prevWord.Equals(HeadStyleKey.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutHeadStyle;
            if (prevWord.Equals(ClefStyleKey.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutClefStyle;
            if (prevWord.Equals(TremoloBeamsKey.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutTremoloBeams;
            if (prevWord.Equals(ChordDiagramsKey.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutChordDiagrams;
            if (prevWord.Equals(ChordTuningKey.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutChordTuning;
            if (prevWord.Equals(ChordNamesKey.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutChordNames;
            if (prevWord.Equals(ChordListKey.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutChordList;
            if (prevWord.Equals(CompressRestsKey.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutCompressRests;
            if (prevWord.Equals(VoltaBracketLength.Key, StringComparison.Ordinal))
                return CompletionContext.AfterLayoutVoltaBracket;
            // `Stem.thickness |` — the word before the caret read WITH its dot.
            if (LanguageVocabulary.LayoutNumberKeyDefault(DottedWordBeforeCursor(text, offset)) != null)
                return CompletionContext.AfterLayoutNumberKey;
            return CompletionContext.LayoutBlock;
        }

        // Inside a "…" string value, the directive that OWNS the string decides the
        // completion. A `title`/`composer` string keeps its snippet (so the caret is served
        // whether it sits just before the opening quote or already inside it). Every other
        // string falls through unchanged.
        //
        // ⚠️ `font "Noto|"` used to be served here with the face list. It is not any more:
        // a bare string after `font` is the REMOVED one-liner (LYS8007), and completing a
        // face into it would help the writer finish a spelling the parser refuses. The face
        // list now has exactly one home — inside `fonts { … }`, handled above.
        switch (KeywordBeforeCurrentString(text, offset))
        {
            case "title" or "composer" or "subtitle" or "poet" or "arranger" or "copyright": return CompletionContext.AfterTitleText;
        }

        if (IsPitchName(prevWord) && SecondWordBeforeCursor(text, offset) == "key")
            return CompletionContext.AfterKeyTonic;


        // `score NAME |` — the header, before its brace: the caret is at the top level
        // (the block stack is empty) on a line that opens with `score` and has not yet
        // reached `{`. The options are a quoted basename, `transpose PITCH` and
        // `pitch MODE` (ParseRenderDeclaration); `pitch |` itself was answered above.
        if (scan.Stack.Count == 0 && !IsInsideStringLiteral(text, offset)
            && IsScoreHeaderPosition(text, offset))
            return CompletionContext.AfterScoreHeader;

        // Right after the `instrument` part property only the known instrument presets
        // are valid — offer those alone (they set clef/tuning defaults). Unlike
        // the music-jargon "clef", "instrument" is an ordinary English word, so the
        // keyword alone is not enough context: it must sit where the part property is
        // actually valid — inside a part { } body and not inside a string — or lyrics
        // like `play my instrument` and titles would have their completion hijacked.
        if (prevWord == "instrument"
            && IsInsidePartBlock(scan.Stack)
            && !IsInsideStringLiteral(text, offset))
            return CompletionContext.AfterInstrument;

        // `midiInstrument "|"` / `midiInstrument "ele|"` / `midiInstrument |` in a part
        // header: LilyPond's 128 General MIDI names, the one value the property takes
        // (owner's request 2026-10-11: the property item used to insert the bare word and
        // leave the writer to know the names). Inside the string the owner is read off its
        // opening quote; before the quote the items bring their own. Gated to a part body
        // like `instrument`, so a lyric or a title holding the word is not hijacked.
        if (IsInsidePartBlock(scan.Stack)
            && (KeywordBeforeCurrentString(text, offset) == "midiInstrument"
                || (prevWord == "midiInstrument" && !IsInsideStringLiteral(text, offset))))
            return CompletionContext.AfterMidiInstrument;

        // `sound "|"` in a part header: Suonatore lists the sounds (its own completion); the server stays out of it.
        if (IsInsidePartBlock(scan.Stack) && KeywordBeforeCurrentString(text, offset) == PartHeaderDefaults.SoundProperty)
            return CompletionContext.AfterSound;

        // `tuning |` in a part header: the tuning words (owner's request 2026-10-24). Gated to a
        // part body like `instrument` — the word is ordinary English in a lyric or a title.
        if (prevWord == "tuning"
            && IsInsidePartBlock(scan.Stack)
            && !IsInsideStringLiteral(text, offset))
            return CompletionContext.AfterTuning;

        // `transposition |` in a part header: the octave markers (owner's request 2026-10-26).
        // Gated like `tuning`.
        if (prevWord == "transposition"
            && IsInsidePartBlock(scan.Stack)
            && !IsInsideStringLiteral(text, offset))
            return CompletionContext.AfterTransposition;

        // `beaming |` in a part header: its word (owner-approved 2026-11-13, grammar
        // evaluation 3). Gated like `transposition`.
        if (prevWord == "beaming"
            && IsInsidePartBlock(scan.Stack)
            && !IsInsideStringLiteral(text, offset))
            return CompletionContext.AfterBeaming;

        // (`removeEmpty` left the part header on 2026-09-08 — it is a score selector now,
        // `staff m as removeEmpty V`, served inside the score branch below.)

        // Right after `pitch ` only its two modes are valid (written / concert —
        // Semantics.ConcertPitch). The word has THREE homes and all three take the same two
        // words: the top-level directive (`pitch concert`), a part header (`part sax { pitch
        // concert }`) and a score header (`score full pitch concert { … }`, where the caret
        // sits BEFORE the brace, so the block stack is the top level's). Gated to those —
        // not a music body, where `pitch` is not a directive, and not a string, so a lyric
        // like "perfect pitch" is not hijacked.
        if (prevWord == "pitch"
            && !IsInsideStringLiteral(text, offset)
            && (InnermostOpenBlock(scan.Stack) == null || IsInsidePartBlock(scan.Stack)))
            // A score header's `pitch` says how that score PRINTS (2026-10-11, option D): its
            // own two words. The header stands on the `score` line, before the brace.
            return InnermostOpenBlock(scan.Stack) == null && OnAScoreHeaderLine(text, offset)
                ? CompletionContext.AfterPagePitch
                : CompletionContext.AfterPitch;

        // `check |` / `check voiceLeading s a |` at the top level (Semantics.CheckPragma, 2026-10-28):
        // the checks, then the parts, highest voice first. The line is read from its start, so a
        // part name typed after the rule (`check voiceLeading s`) still answers with the parts.
        if (InnermostOpenBlock(scan.Stack) == null && CheckLineWordsBeforeCaret(text, offset) is int done)
            return done == 0 ? CompletionContext.AfterCheck : CompletionContext.AfterCheckArguments;

        // The top-level `capo |` (Semantics.CapoDirective, 2026-10-31): the ranked frets.
        if (InnermostOpenBlock(scan.Stack) == null && prevWord == CapoDirective.Keyword
            && !IsInsideStringLiteral(text, offset))
            return CompletionContext.AfterCapo;

        // (`marks` left the top level and the score body on 2026-09-11 — it is a key of
        // `layout { }` now, served inside the layout branch above.)

        // Right after `repeat ` in MUSIC only its kinds fit (tremolo —
        // SyntaxFacts.RepeatKindVocabulary). `repeat` is an ordinary English word,
        // so the position has to be one where the keyword is read as one: inside some block
        // (music is always braced), not a part header, not a string, and nowhere under a
        // `lyrics` frame — a syllable body is unquoted words, and "repeat after me" is a
                 // lyric, not a directive.
        // `tuplet 3/2 |`: the one word that may stand between the ratio and the body (GRAMMAR
        // TupletExpression). Under the same roof as `repeat` below: music is always braced, and a
        // lyric or a string may hold these words as plain text.
        if (IsAfterTupletRatio(text, offset)
            && scan.Stack.Count > 0
            && !IsInsidePartBlock(scan.Stack)
            && !IsInsideStringLiteral(text, offset)
            && !scan.Stack.Any(b => IsLyricsFrame(b.Frame)))
            return CompletionContext.AfterTupletRatio;

        if (prevWord == "repeat"
            && scan.Stack.Count > 0
            && !IsInsidePartBlock(scan.Stack)
            && !IsInsideStringLiteral(text, offset)
            && !scan.Stack.Any(b => IsLyricsFrame(b.Frame)))
            return CompletionContext.AfterRepeat;

        // Right after `section `: offer the section names known to the piece but not yet
        // declared in this scope, not the property list. Two scopes carry a fill-in:
        // inside a part { } / lyrics { } container (by-part inner section) and at the
        // top level (by-section declaration, filled from the form's references).
        // `section` inside a music body is not a declaration site, so it is skipped.
        if (prevWord == "section"
            && !IsInsideStringLiteral(text, offset)
            && (IsInsideSectionContainer(scan.Stack) || InnermostOpenBlock(scan.Stack) == null))
            return CompletionContext.AfterSection;

        // Directly inside a part { } header (and not after one of the
        // value-taking keywords above): offer the part property names — a part
        // body holds properties (and inner sections), never notes.
        if (IsInsidePartBlock(scan.Stack) && !IsInsideStringLiteral(text, offset))
            return CompletionContext.PartBlock;

        // Inside form [name] { … } the body is a playback order (section names and
        // navigation marks), not music — so it gets its own completions, never note
        // names. The `form` keyword is the frame's Prefix when the form is named and its
        // Name when it is not (the file's default form, or a score's own `form { … }`).
        if (scan.Stack.Count > 0
            && (scan.Stack[^1].Frame.Prefix == "form" || scan.Stack[^1].Frame.Name == "form"))
            return CompletionContext.FormBlock;

        // `form |` in a score — the top-level forms it may pick (LYS1018 otherwise).
        if (prevWord == "form" && IsInsideScoreBlock(scan.Stack) && !IsInsideStringLiteral(text, offset))
            return CompletionContext.AfterScoreForm;

        // Inside score name { } / grandStaff { }: the body is a render spec.
        // After its reference keywords only the declared part names fit.
        if (IsInsideScoreBlock(scan.Stack))
        {
            // `… as |` → a display selector, but which one depends on what the `as`
            // governs: `tab … as` takes numbers|full, `chords … as` takes
            // roman|names.
            if (prevWord == "as")
                return AsSelectorContext(text, offset);
            // `tab bass5 m as 8vb ▮`: one `as` takes the style and the octave (2026-10-28), so
            // after one of them the other kind is still offered, and the row may end here.
            // `tab bass as removeEmpty ▮` (2026-11-20): hara-kiri's values, as a staff's.
            if (TabAwaitsRemoveEmptyValue(text, offset))
                return CompletionContext.AfterRemoveEmpty;
            if (TabSelectorsWritten(text, offset) is { Count: > 0 })
                return CompletionContext.AfterTabSelectorChain;

            // ⚠️ THE STAFF / OSSIA ROW IS READ BY THE GRAMMAR, not by counting words back
            // from the caret: it carries FOUR optional clauses (`staff [~] [CLEF] NAME
            // ["display"] [as SELECTOR …]`) and every word-count rule answered only the
            // spellings someone had thought to add. ScanStaffRow replays the body's tokens
            // and says where in the row the caret is; these five returns are the whole row.
            // (A bare-part-name group refuses `staff` outright, so it keeps its own list.)
            if (scan.Stack.Count > 0
                && !IsBarePartNameGroup(scan.Stack[^1].Frame.Name)
                && !IsInsideStringLiteral(text, offset))
            {
                var row = ScanStaffRow(text, scan.Stack[^1].OpenIndex + 1, offset);
                if (row.IsRow)
                {
                    bool inGroup = IsStaffGroupKeyword(scan.Stack[^1].Frame.Name);
                    // A selector keyword with its value still missing.
                    if (row.OpenSelector == "lines")
                        return CompletionContext.AfterStaffLinesValue;
                    if (row.OpenSelector == "removeEmpty")
                        return CompletionContext.AfterRemoveEmpty;
                    if (row.OpenSelector == "pitch")
                        return CompletionContext.AfterPagePitch;
                    // Inside the `as` clause: the FIRST selector must follow the `as` (the
                    // row cannot end there — ConsumeStaffSelectors reports a bare `as`),
                    // while after a complete one the chain may continue OR the row may end.
                    if (row.AfterAs)
                        return row.Selectors.Count == 0
                            ? CompletionContext.AfterStaffLinesAs
                            : inGroup
                                ? CompletionContext.AfterGroupStaffSelectorChain
                                : CompletionContext.AfterStaffSelectorChain;
                    if (!row.HasName)
                        return row.HasClef
                            ? CompletionContext.AfterStaffClefRef
                            : CompletionContext.AfterStaffRef;
                    return inGroup
                        ? CompletionContext.AfterGroupStaffAttachName
                        : CompletionContext.AfterStaffAttachName;
                }
            }

            // `chords prog for ▮` / `chords for ▮` on a score row: whose reading the row prints.
            if (IsChordForSlot(text, offset, prevWord))
                return CompletionContext.AfterChordForTarget;
            switch (prevWord)
            {
                // `tab` references a part too, and an optional tuning may precede the
                // name (`tab drop-d melody`) — its own list, parts and tunings.
                case "tab": return CompletionContext.AfterTabRef;
                // `condensedStaff ▮` / `combinedStaff ▮` before the brace: the optional clef,
                // or the brace itself (owner's request 2026-10-24).
                case "condensedStaff" or "combinedStaff": return CompletionContext.AfterOneStaffKeyword;
                case "chords": return CompletionContext.AfterChordsRef;
                // `strokes ▮`: the strokes parts (owner's request 2026-11-01: `score { strokes ▮`
                // offered nothing; `rhythm` is the one thing that fits).
                case "strokes": return CompletionContext.AfterStrokesRef;
                // `chords NAME plays ▮` / `chords plays ▮`: the strokes part the row plays.
                case "plays":
                    if (SecondWordBeforeCursor(text, offset) == "chords" || ThirdWordBeforeCursor(text, offset) == "chords")
                        return CompletionContext.AfterPlaysTarget;
                    break;
                case "lyrics": return CompletionContext.AfterLyricsRef;
                // `lyrics NAME on ▮` on a score row: the part or voice the row follows.
                case "on":
                    if (ThirdWordBeforeCursor(text, offset) == "lyrics" || SecondWordBeforeCursor(text, offset) == "lyrics")
                        return CompletionContext.AfterSingsTarget;
                    break;
                // (`lines` / `removeEmpty` value slots were read here by walking back for a
                // governing `as`; ScanStaffRow above answers them from the row's own shape.)

                // (The bare MIDI-only row's `instrument` / `octave` options were served here
                // with an empty list while the parser still accepted them. They were removed
                // from the language on 2026-09-12 — dead, undocumented, and written in none
                // of the 27,095 .lys on this machine — so the words are stray items now and
                // the score's own list, which names what a score body holds, is the answer.)
            }
            // `tab TUNING ▮` — a tuning was written (ParseTabRender takes one before the
            // part), so the part name is what comes next — or, the tuning word being a
            // legal part name too (`tab bass`), the style selector.
            if (SecondWordBeforeCursor(text, offset) == "tab"
                && LanguageVocabulary.TuningNames.Contains(prevWord))
                return CompletionContext.AfterTabTuningRef;
            // What a staff GROUP's body accepts is narrower than the score's, and the
            // parser says so with its own diagnostics — so the popup must not offer the
            // wider list inside one:
            //   condensedStaff { combinedStaff … } → LYS6004 "cannot contain"
            //   grandStaff     { combinedStaff … } → LYS6011 "cannot contain"
            if (scan.Stack.Count > 0)
            {
                string block = scan.Stack[^1].Frame.Name;
                // condensedStaff / combinedStaff take BARE PART NAMES only — no clef
                // word before a name, so not the `staff` list.
                if (IsBarePartNameGroup(block))
                    return CompletionContext.BarePartNameList;
                // grandStaff / staffGroup / choirStaff take `staff` items and
                // `lyrics NAME` verse rows (ParseGrandStaffRender; else LYS6011).
                if (IsStaffGroupKeyword(block))
                {
                    // (A `staff` row inside the group — at any of its lengths — was answered
                    // by ScanStaffRow above, which knows it is in a group.)
                    // `lyrics NAME ▮` inside the group: a verse row states its
                    // binding here too (`sings PART`), then the group's own
                    // narrow continuations.
                    if (SecondWordBeforeCursor(text, offset) == "lyrics")
                        return CompletionContext.AfterGroupLyricsRowAttachName;
                    return CompletionContext.StaffGroupBlock;
                }
            }
            // `tab NAME |` / `tab TUNING NAME |`: after the part name, offer the
            // `as numbers|full` style selector (plus the normal continuations) — the tab
            // sibling of the chords and staff rows below. The staff and chords rows had
            // their `as` continuation and the tab row fell to the plain score list until
            // 2026-09-10. (`tab TUNING |` was answered above.)
            if (SecondWordBeforeCursor(text, offset) == "tab"
                || (ThirdWordBeforeCursor(text, offset) == "tab"
                    && LanguageVocabulary.TuningNames.Contains(SecondWordBeforeCursor(text, offset))))
                return CompletionContext.AfterTabAttachName;
            // `chords NAME |`: after the chord row's name, offer the
            // `as roman|names` display selector (plus the normal
            // continuations, so a following render item is not blocked).
            if (SecondWordBeforeCursor(text, offset) == "chords")
                return CompletionContext.AfterChordAttachName;
            // `lyrics NAME |`: after the row's track name, offer the `sings`
            // binding (plus the normal continuations) — the row states the same
            // binding the definition does.
            if (SecondWordBeforeCursor(text, offset) == "lyrics")
                return CompletionContext.AfterLyricsRowAttachName;
            // (Every position of a `staff` / `ossia` row — the bare keyword, after a clef,
            // after the name, inside the `as` chain — was answered by ScanStaffRow above.
            // The word-count rules that used to stand here read three of those positions and
            // missed four spellings; the row is read by its grammar now.)
            return CompletionContext.ScoreBlock;
        }

        // `lyrics ▮` at a DEFINITION site (outside a score block): the optional
        // voice-binding name aligns the track to a voice/part (`lyrics sop { … }`), so
        // offer the declared voice/part names — not the note stream. (A score-block
        // `lyrics NAME` is a row reference, handled as AfterLyricsRef above.)
        if (prevWord == "lyrics" && !IsInsideStringLiteral(text, offset))
            return CompletionContext.AfterLyricsName;

        // `lyrics NAME ▮` at a DEFINITION site: the binding keyword — `lyrics ja
        // sings vocal { }` states at the DEFINITION which melody the track sings
        // (user decision 2026-08-19; a score only PLACES the row). A `{` between
        // the words empties the scanned word, so a track BODY never triggers it;
        // a score-block `lyrics` row was answered inside the score branch above.
        if (SecondWordBeforeCursor(text, offset) == "lyrics"
            && !IsInsideStringLiteral(text, offset))
            return CompletionContext.AfterLyricsTrackName;

        // `chords NAME ▮` / `chords [NAME] for ▮` at a definition site: the `for PART` pair —
        // the part whose letters the track is typed in (owner's decision 2026-10-28). A `{`
        // between the words empties the scanned word, so a track BODY never triggers it.
        if (!IsInsideStringLiteral(text, offset))
        {
            if (IsChordForSlot(text, offset, prevWord))
                return CompletionContext.AfterChordForTarget;
            if (SecondWordBeforeCursor(text, offset) == "chords" && prevWord.Length > 0)
                return CompletionContext.AfterChordsTrackName;
        }

        // Inside a lyrics BODY — a by-section `lyrics w { | }` cell, a by-part track's
        // inner `section A { | }`, a note-bound `lyrics { | }` — syllables are typed, not
        // completed; the verse header `[N. … ]` is what the popup can offer. Without this
        // the body fell through to the MusicBlock list and proposed pitches and
        // articulations at every syllable (2026-09-10). The one-frame case — the top-level
        // track itself — keeps its section-scaffold list below.
        if (IsInsideLyricsBody(scan.Stack) && !IsInsideStringLiteral(text, offset))
            return CompletionContext.LyricsBody;

        // Directly inside a top-level `lyrics [name] { }` track (NOT a note-bound section
        // cell like `section A { melody {} lyrics {} }`, and NOT an inner section's syllable
        // body): the body holds `section NAME { syllables }`, so offer the document's section
        // names as `section NAME { }` scaffolds instead of note names.
        if (IsInsideTopLevelLyricsBlock(scan.Stack) && !IsInsideStringLiteral(text, offset))
            return CompletionContext.LyricsBlock;

        // Directly inside a top-level `chords NAME { }` track — the chords dual of the line
        // above. In the by-part grouping this level holds `section NAME { … }` cells, and a
        // chord entry written BESIDE them never renders (ChordNameCollector reads the
        // sections once HasSections; in a by-part file a flat track is LYS2011 outright).
        // The context is structural only: whether the cells or the chord vocabulary fit here
        // depends on the form, which GetChordsTrackCompletions reads.
        if (IsInsideTopLevelChordsTrack(scan.Stack) && !IsInsideStringLiteral(text, offset))
            return CompletionContext.ChordsTrackBody;

        // Directly inside a top-level `section { }` in a doc WITH parts: the body holds PART
        // BLOCKS (`melody { … }`), not notes — so offer the declared parts as cell scaffolds,
        // not the pitch letters. (A section in a NO-parts doc is a single voice and keeps its
        // note completions; a section nested in a part is a by-part cell, likewise music.)
        // …and in a NO-parts doc whose section holds TRACK cells only (a chord chart: `section A
        // { chords harmony { … } }`, as Orecchiante writes one): beside the cells, not a single
        // voice's music (owner's report 2026-11-16 — the list offered pitch letters after a
        // section's chords cell).
        if (IsInsideTopLevelSectionBody(scan.Stack)
            && (HasDeclaredParts(text) || SectionHoldsTrackCellsOnly(text, scan.Stack[0].OpenIndex, offset))
            && !IsInsideStringLiteral(text, offset))
            return CompletionContext.SectionBlock;

        // `instrument ▮` in the music — the part changes instrument there
        // (docs/eval4-features-design.md §1): the presets, as after the part property. A lyrics
        // body has been answered above, so a sung "instrument" is not taken for the keyword.
        if (prevWord == "instrument" && scan.Stack.Count > 0 && !IsInsideStringLiteral(text, offset))
            return CompletionContext.AfterInstrument;

        if (i >= 0 && text[i] == '{')
            return CompletionContext.MusicBlock;

        // Check if inside braces (ignoring braces in strings/comments). RawBraceDepth
        // keeps this exact arithmetic — a depth driven negative by a stray `}` is not
        // the same as an empty open-block stack.
        return scan.RawBraceDepth > 0 ? CompletionContext.MusicBlock : CompletionContext.TopLevel;
    }

    [GeneratedRegex(@"(?:^|[\s{}])lyrics[ \t]+[^\s{}""]*\z")]
    private static partial Regex ContextPartLyricsWordRegex();

    /// <summary>True for a bare pitch-name word (c…b with optional is/es
    /// accidental suffixes) — the tonic between `key` and its mode.</summary>
    internal static bool IsPitchName(string word)
        => BareNoteNameRegex().IsMatch(word);

    /// <summary>The word before <see cref="WordBeforeCursor"/> — "key" in
    /// <c>key a m|</c>, where the partial word is "m" and the previous is "a".</summary>
    internal static string SecondWordBeforeCursor(string text, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';
        int i = offset;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // skip the partial word
        while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // the previous word
        while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
        int end = i;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // the word before it
        return text.Substring(i, end - i);
    }

    /// <summary>The word before <see cref="SecondWordBeforeCursor"/> — "lyrics" in
    /// <c>lyrics ja on vo|</c>. Like its sibling, any non-word, non-space
    /// character (a brace, a quote) empties the scanned word.</summary>
    internal static string ThirdWordBeforeCursor(string text, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';
        int i = offset;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // skip the partial word
        for (int back = 0; back < 2; back++)
        {
            while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
            while (i > 0 && IsWordChar(text[i - 1])) i--;    // one full word back
        }
        while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
        int end = i;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // the third word back
        return text.Substring(i, end - i);
    }

    /// <summary>
    /// True when the selector word just before the cursor (<c>lines</c> / <c>removeEmpty</c>)
    /// is governed by a staff or ossia item's <c>as</c>: walking back over the words before
    /// it, an <c>as</c> is met before any render keyword or non-word. <c>staff m as lines 1
    /// removeEmpty |</c> qualifies (the chain shares one <c>as</c>); a bare <c>lines</c> row
    /// or a part named <c>removeEmpty</c> placed as a MIDI-only item does not.
    /// </summary>
    private static bool StaffAsGoverns(string text, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';
        int i = offset;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // the partial value word
        while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // the selector word itself
        while (i > 0)
        {
            while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
            int end = i;
            while (i > 0 && IsWordChar(text[i - 1])) i--;
            if (end == i) return false; // a brace or a quoted name — no `as` governs this
            string w = text.Substring(i, end - i);
            if (w == "as") return true;
            if (w is "staff" or "ossia" or "tab" or "chords" or "lyrics") return false;
        }
        return false;
    }

    /// <summary>
    /// Which display selector an <c>as</c> in a score block governs. <c>tab … as</c>
    /// takes <c>numbers | full</c>; a <c>chords</c> row's <c>as</c> takes
    /// <c>roman | names</c>. The word right before <c>as</c> is the target NAME
    /// in every case, so it can't disambiguate — scan the words before <c>as</c> for
    /// the nearest governing keyword. A <c>chords</c> seen first is the chord display;
    /// a <c>tab</c> seen first is the tab style; a <c>staff</c> or <c>ossia</c> seen
    /// first is the staff-line selector (<c>as lines N</c>). Anything else keeps the
    /// chord default.
    /// </summary>
    internal static CompletionContext AsSelectorContext(string text, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';
        int i = offset;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // the partial display word
        while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
        while (i > 0 && IsWordChar(text[i - 1])) i--;        // the `as` itself
        while (i > 0)
        {
            while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
            int end = i;
            while (i > 0 && IsWordChar(text[i - 1])) i--;
            if (end == i) break; // a non-word char (a brace or a quoted name) — give up
            string w = text.Substring(i, end - i);
            if (w == "chords") return CompletionContext.AfterChordDisplayAs;
            if (w == "tab") return CompletionContext.AfterTabDisplayAs;
            // `staff m as |` / `ossia m as |` — the staff selectors (`lines N`,
            // `removeEmpty V`; one `as`, any order).
            if (w == "staff" || w == "ossia") return CompletionContext.AfterStaffLinesAs;
        }
        return CompletionContext.AfterChordDisplayAs;
    }

    /// <summary>
    /// True when <paramref name="offset"/> sits inside a <c>score … { }</c> body or
    /// one of the staff GROUPS nested in it. A score block usually carries a name
    /// (<c>score sheet {</c> / <c>score practice {</c>) between the keyword
    /// and the brace, so the innermost-block scan must skip one quoted or bare
    /// name before reading the keyword.
    /// </summary>
    internal static bool IsInsideScoreBlock(string text, int offset)
        => IsInsideScoreBlock(new BlockContextScan(text, offset).Stack);

    /// <summary>The staff-group keywords whose <c>{ }</c> body is part of the render
    /// spec: they open a block directly inside a score.</summary>
    /// <remarks>
    /// ⚠️ The first three take <c>staff</c> ITEMS; <c>condensedStaff</c> and
    /// <c>combinedStaff</c> take BARE PART NAMES (a staff or a group inside one is a
    /// parse error — see ParseBarePartNameMembers), which is why the context split in
    /// DetermineContext hands those two the part names instead of the render keywords.
    /// </remarks>
    private static bool IsStaffGroupKeyword(string w) =>
        w is "grandStaff" or "staffGroup" or "choirStaff"
          or "condensedStaff" or "combinedStaff";

    /// <summary>The two groups whose body is a list of bare part names.</summary>
    internal static bool IsBarePartNameGroup(string w) =>
        w is "condensedStaff" or "combinedStaff";

    /// <summary>
    /// ★ WHEN A ROW NEEDS THIS READER, AND WHEN COUNTING WORDS IS STILL ENOUGH.
    /// </summary>
    /// <remarks>
    /// The score body's rows are read two ways and that is deliberate, not drift. A row is
    /// WORD-COUNTABLE — <c>SecondWordBeforeCursor</c> / <c>ThirdWordBeforeCursor</c> answer
    /// it — exactly while every optional clause is
    /// <list type="number">
    /// <item>BOUNDED (no <c>{ … }</c> repetition in the grammar), and</item>
    /// <item>made of BARE WORDS only — no sigil, no quoted string.</item>
    /// </list>
    /// ⚠️ Condition 2 is not about length: the word walkers stop dead at a non-word
    /// character, so ONE <c>~</c> or one <c>"…"</c> anywhere in the row hides everything
    /// before it, at any distance. That is why <c>staff ~m |</c> and
    /// <c>staff m "Violin I" |</c> failed the same day as the unbounded
    /// <c>as lines 1 |</c> chain.
    /// <para>Measured 2026-09-12 (session 374) — the state of every row:</para>
    /// <list type="bullet">
    /// <item><c>staff</c>: <c>['~'] [Clef] Name [String] ['as' Sel {Sel}]</c> — fails 1 AND
    /// 2 ⇒ THIS READER.</item>
    /// <item><c>ossia</c>: <c>[Clef] Name ['as' Sel {Sel}]</c> — fails 1 (the same chain)
    /// ⇒ THIS READER.</item>
    /// <item><c>tab</c>: <c>[Tuning] Name ['as' Style]</c> — two clauses, both bare and
    /// bounded ⇒ word count is enough.</item>
    /// <item><c>chords</c>: <c>Name ['as' Mode]</c> ⇒ word count.</item>
    /// <item><c>lyrics</c>: <c>Name ['sings' Part]</c> ⇒ word count.</item>
    /// <item>the bare MIDI-only row: <c>Name {'instrument' X | 'octave' N}</c> — REPEATABLE
    /// (ParseMidiPartRender's <c>while</c>), so it fails 1. It is not read by anything
    /// today: measured, the popup offers neither option after the part name, and
    /// <c>n octave |</c> falls to the part header's <c>absolute|relative</c> where this row
    /// takes a NUMBER. Open — see ScoreRowSpellingMatrixTests.</item>
    /// </list>
    /// ⇒ <b>A row joins this reader when its clause list stops satisfying 1 and 2</b>, not
    /// before: the rows above are correct as they stand, and rewriting a correct reader buys
    /// nothing but risk. What makes that safe is that the day cannot pass unnoticed —
    /// ScoreRowSpellingMatrixTests pins every legal spelling of every row AND asserts that a
    /// word the row does not take starts a NEW row, so a clause added to the parser turns it
    /// red and sends the writer here.
    /// </remarks>
    private static class RowReadingRule { }

    /// <summary>
    /// How far through a <c>staff</c> / <c>ossia</c> row the caret is — read by REPLAYING
    /// THE GRAMMAR over the row's tokens, not by counting words back from the caret.
    /// See <see cref="RowReadingRule"/> for which rows need this and which do not.
    /// </summary>
    /// <remarks>
    /// ⚠️⚠️ THE WORD COUNTING IS WHAT KEPT BREAKING. The row is
    /// <c>'staff' , ['~'] , [ClefName] , PartRef , [String] , [ 'as' , StaffSelector ,
    /// { StaffSelector } ]</c> (ParseStaffRender / ConsumeStaffSelectors) — FOUR optional
    /// clauses — so "the word two back is <c>staff</c>" answers only the shortest spelling.
    /// Measured 2026-09-12, every one of these fell through to the plain score list:
    /// <c>staff ~m |</c>, <c>staff m "Violin I" |</c>, <c>staff m as lines 1 |</c> (the
    /// chain the grammar spells with <c>{ … }</c>), and — until the leg before —
    /// <c>staff treble m |</c>. Each was one more special case to bolt on; the row is
    /// small enough to just read.
    /// </remarks>
    private readonly record struct StaffRow(
        /// <summary>The caret is inside a <c>staff</c>/<c>ossia</c> row (not a tab/chords/
        /// lyrics row, a group, or a bare MIDI-only part name).</summary>
        bool IsRow,
        /// <summary>A clef word has been written before the name.</summary>
        bool HasClef,
        /// <summary>The part name has been written.</summary>
        bool HasName,
        /// <summary>The single <c>as</c> has been written.</summary>
        bool AfterAs,
        /// <summary>A selector keyword whose value is still missing (<c>lines</c> /
        /// <c>removeEmpty</c>), else null.</summary>
        string? OpenSelector,
        /// <summary>The selectors already complete in this row's chain.</summary>
        List<string> Selectors,
        /// <summary>The row is an <c>ossia</c>, which takes no <c>pitch</c>: it prints as its
        /// part's staff does (ConsumeStaffSelectors refuses it).</summary>
        bool IsOssia = false);

    /// <summary>The selector keywords of a staff row (<c>as lines 1 removeEmpty all</c> —
    /// one <c>as</c>, then any of these in any order, ConsumeStaffSelectors).</summary>
    private static bool IsStaffSelectorWord(string w) => w is "lines" or "removeEmpty" or "pitch";

    /// <summary>
    /// Replays the score body from its <c>{</c> to the caret and reports the state of the
    /// row the caret is in. The partial word being typed is NOT part of the row (it is what
    /// the popup is completing), so the replay stops where that word starts.
    /// </summary>
    private static StaffRow ScanStaffRow(string text, int bodyStart, int offset)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '-';
        int limit = Math.Min(offset, text.Length);
        while (limit > bodyStart && IsWordChar(text[limit - 1])) limit--;   // drop the partial word

        var row = new StaffRow(false, false, false, false, null, []);
        bool inLine = false, inBlock = false;
        for (int i = bodyStart; i < limit; i++)
        {
            char c = text[i];
            if (inLine) { if (c == '\n') inLine = false; continue; }
            if (inBlock) { if (c == '/' && i > bodyStart && text[i - 1] == '*') inBlock = false; continue; }
            if (c == '/' && i + 1 < limit && text[i + 1] == '/') { inLine = true; continue; }
            if (c == '/' && i + 1 < limit && text[i + 1] == '*') { inBlock = true; continue; }
            if (char.IsWhiteSpace(c)) continue;
            if (c == '"')
            {
                // A quoted display name closes nothing: `staff m "Violin I"` may still take
                // the `as` clause. Any other string in here is not a row of ours anyway.
                i++;
                while (i < limit && text[i] != '"') i++;
                continue;
            }
            if (c == '~')
                continue;                                   // `staff ~m` — the label suppressor
            if (!IsWordChar(c))
            {
                // A brace opens a group body, whose rows are scanned from ITS own start.
                row = new StaffRow(false, false, false, false, null, []);
                continue;
            }
            int start = i;
            while (i < limit && IsWordChar(text[i])) i++;
            string w = text[start..i];
            i--;                                            // the loop's ++ steps past the word

            if (row.IsRow)
            {
                if (row.OpenSelector is { } open)           // the value of `lines` / `removeEmpty`
                {
                    row.Selectors.Add(open);
                    row = row with { OpenSelector = null };
                    continue;
                }
                if (row.AfterAs)
                {
                    if (IsStaffSelectorWord(w)) { row = row with { OpenSelector = w }; continue; }
                    // Anything else ends the row (the selector list is closed).
                }
                else if (!row.HasName)
                {
                    // A clef may stand before the name — but a clef word is a legal part NAME
                    // too, so the FIRST clef word is recorded as the clef and a following word
                    // becomes the name. (`staff bass` alone stays "no name yet": which reading
                    // it is depends on the document, which GetStaffClefRefCompletions asks.)
                    if (!row.HasClef && LanguageVocabulary.ClefNames.Contains(w))
                    {
                        row = row with { HasClef = true };
                        continue;
                    }
                    // `staff bass as …`: the clef word WAS the part (`as` names no part — the
                    // parser reads it as the selectors' `as`), so the row is past its name and in
                    // its selectors (owner's report 2026-11-20: `staff bass as removeEmpty ▮`
                    // offered no value — the `as` had been read as the part name).
                    if (row.HasClef && w == "as")
                    {
                        row = row with { HasClef = false, HasName = true, AfterAs = true };
                        continue;
                    }
                    row = row with { HasName = true };
                    continue;
                }
                else if (w == "as") { row = row with { AfterAs = true }; continue; }
                // else: the row ended and this word opens the next one — fall through.
            }
            // Not in a row (or the row just ended): a `staff`/`ossia` keyword opens one; any
            // other word is some other row (a keyword's, or a bare MIDI-only part name) and
            // the caret is not in a staff row until the next keyword.
            row = w is "staff" or "ossia"
                ? new StaffRow(true, false, false, false, null, [], IsOssia: w == "ossia")
                : new StaffRow(false, false, false, false, null, []);
        }
        return row;
    }

    /// <summary>The selectors already written in the staff row at <paramref name="offset"/>
    /// — what the chain position must NOT offer a second time. Empty anywhere else.</summary>
    internal static IReadOnlyList<string> StaffSelectorsWritten(string text, int offset)
    {
        var scan = new BlockContextScan(text, offset);
        if (scan.Stack.Count == 0)
            return [];
        var row = ScanStaffRow(text, scan.Stack[^1].OpenIndex + 1, offset);
        if (!row.IsRow)
            return [];
        // An ossia takes no `pitch`: offering it would propose an error.
        return row.IsOssia && !row.Selectors.Contains("pitch") ? [.. row.Selectors, "pitch"] : row.Selectors;
    }

    /// <summary>Whether the caret's line opens a score header (<c>score NAME … pitch |</c>):
    /// the line, up to the caret, starts with the <c>score</c> keyword.</summary>
    private static bool OnAScoreHeaderLine(string text, int offset)
    {
        int start = text.LastIndexOf('\n', Math.Max(0, Math.Min(offset, text.Length) - 1)) + 1;
        return ContextScoreHeaderLineRegex().IsMatch(text[start..Math.Min(offset, text.Length)]);
    }

    [GeneratedRegex(@"^\s*score\b")]
    private static partial Regex ContextScoreHeaderLineRegex();

    /// <summary>Whether the caret is in an <c>ossia</c> row — whose selector lists leave out
    /// <c>pitch</c> (it prints as its part's staff does).</summary>
    internal static bool InAnOssiaRow(string text, int offset)
    {
        var scan = new BlockContextScan(text, offset);
        return scan.Stack.Count > 0 && ScanStaffRow(text, scan.Stack[^1].OpenIndex + 1, offset) is { IsRow: true, IsOssia: true };
    }

    private static bool IsScoreBlockOpener(string text, int braceIndex)
    {
        static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';
        int j = braceIndex - 1;
        while (j >= 0 && char.IsWhiteSpace(text[j])) j--;
        // Read the word (or quoted name) directly before the brace.
        string w1;
        if (j >= 0 && text[j] == '"')
        {
            j--;
            while (j >= 0 && text[j] != '"') j--;
            j--;
            w1 = ""; // a quoted label — the keyword sits before it
        }
        else
        {
            int end = j + 1;
            while (j >= 0 && IsWordChar(text[j])) j--;
            w1 = text.Substring(j + 1, end - (j + 1));
        }
        if (w1 == "score" || IsStaffGroupKeyword(w1))
            return true;
        // Blocks that take NO name before their brace: if w1 is one of these,
        // this brace opens that block, not a score.
        // ...unless the keyword is the score's NAME: `score chords {` names a score
        // `chords` (the owner's report, 2026-10-25: its rows were read as a definition's,
        // so `lyrics words ▮` offered no `sings` in the score).
        if (IsNamelessBlockKeyword(w1))
            return PreviousWord(text, j) == "score";
        // Otherwise w1 was a bare name or a quoted label (w1 == ""): walk back over the rest
        // of the header looking for `score`.
        //
        // ⚠️ THE BUDGET IS THE GRAMMAR'S, not a guess. ScoreDecl is
        // `'score' , [ Identifier ] , { ScoreOption } , '{'` with
        // `ScoreOption = 'transpose' PitchToken | 'pitch' PitchMode`; the longest header is
        // `score out transpose d pitch concert {`: six tokens, five of them behind the one
        // already read, and the budget keeps one to spare. It walked back TWO until
        // 2026-09-12, which covered `score {` and `score out {` and nothing else — so a score with ANY
        // option was not recognized as a score at all and its body fell through to the MUSIC
        // completions (measured: 98 items opening `c d e f g a b` at `score transpose d
        // { |`, where a score offers its 17 render items). The walk still stops dead at a
        // token that is not part of a header — punctuation, a brace, or a block keyword —
        // so a longer budget cannot reach past the construct it is reading.
        const int HeaderTokensBehindTheName = 6;
        for (int skip = 0; skip < HeaderTokensBehindTheName; skip++)
        {
            while (j >= 0 && char.IsWhiteSpace(text[j])) j--;
            if (j < 0) return false;
            if (text[j] == '"')
            {
                j--;
                while (j >= 0 && text[j] != '"') j--;
                j--;
                continue;
            }
            int e2 = j + 1;
            while (j >= 0 && IsWordChar(text[j])) j--;
            string w = text.Substring(j + 1, e2 - (j + 1));
            // A non-word character (a brace, a slash, the `~` of a silent section): the
            // header ended here and it never said `score`. Also the loop's floor — the
            // scan index does not move on an empty token.
            if (w.Length == 0)
                return false;
            if (w == "score" || IsStaffGroupKeyword(w))
                return true;
            if (IsNamelessBlockKeyword(w))
                return PreviousWord(text, j) == "score";
            // else a name — keep walking back
        }
        return false;
    }

    private static bool IsNamelessBlockKeyword(string word)
        => word is "section" or "part" or "phrase" or "form" or "chords" or "strokes"
            or "lyrics" or "voice" or "tuplet" or "grace" or "acciaccatura"
            or "appoggiatura" or "afterGrace" or "repeat" or "ossia" or "tab";

    /// <summary>The word ending at or before <paramref name="j"/>, past whitespace; empty at
    /// punctuation or the text's start.</summary>
    private static string PreviousWord(string text, int j)
    {
        while (j >= 0 && char.IsWhiteSpace(text[j])) j--;
        int end = j + 1;
        while (j >= 0 && (char.IsLetterOrDigit(text[j]) || text[j] == '_')) j--;
        return text[(j + 1)..end];
    }

    /// <summary>
    /// When the cursor sits at the VALUE of a grob override on the current line
    /// (<c>override [once] Grob.property = |</c>, optionally with a partial value already
    /// typed), returns the property name (e.g. "color"); otherwise null. Line-scoped and
    /// gated to an <c>override</c> statement so a stray <c>x = </c> elsewhere is unaffected.
    /// </summary>
    internal static string? OverrideValueProperty(string text, int offset)
    {
        int lineStart = Math.Min(offset, text.Length);
        while (lineStart > 0 && text[lineStart - 1] != '\n') lineStart--;
        var line = text.Substring(lineStart, Math.Min(offset, text.Length) - lineStart);
        var m = OverrideValueRegex().Match(line);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>
    /// Finds the key signature in force at <paramref name="offset"/> by scanning back
    /// for the nearest preceding <c>key &lt;tonic&gt; &lt;mode&gt;</c> declaration, and
    /// returns its sharp(+)/flat(-) count (0 = C major / no key found).
    /// </summary>
    private static int CurrentKeySharps(string text, int offset) => CurrentKey(text, offset).Sharps;

    /// <summary>
    /// The key in force at <paramref name="offset"/>: its tonic LETTER and its signature —
    /// the LAST <c>key</c> declaration before the caret, C major when there is none. ONE
    /// spelling for every reader that asks (the pitch rows, the chord lists in music, in
    /// <c>@chord(…)</c> and in <c>chords { }</c>), so the key the pitches are spelled for
    /// and the key the chords are built on cannot be two different keys.
    /// </summary>
    internal static (char Tonic, int Sharps) CurrentKey(string text, int offset)
    {
        if (offset > text.Length) offset = text.Length;
        var prefix = text.Substring(0, offset);
        // tonic carries its own accidental suffix (fis, bes, …); mode is a word.
        var matches = KeyDeclRegex().Matches(prefix);
        if (matches.Count == 0) return ('c', 0);
        var last = matches[matches.Count - 1];
        return (char.ToLowerInvariant(last.Groups[1].Value[0]),
            LilySharp.Core.Music.KeySpelling.SharpsFor(
                last.Groups[1].Value, last.Groups[2].Value) ?? 0);
    }

    /// <summary>
    /// The annotation whose argument list the caret sits in — "chord" for
    /// <c>@chord(|)</c>, "notehead" for <c>@notehead(|)</c> — or null when the
    /// caret is not inside one. Scans back on the current line to the nearest
    /// unclosed '(' and reads the word in front of it.
    /// </summary>
    internal static string? AnnotationArgumentName(string text, int offset)
    {
        for (int i = Math.Min(offset, text.Length) - 1; i >= 0; i--)
        {
            char c = text[i];
            if (c is ')' or '\n' or '\r')
                return null; // past a close paren, or off the line — not inside
            if (c != '(')
                continue;
            int e = i - 1, s = i - 1;
            while (s >= 0 && char.IsLetter(text[s])) s--;
            string name = s + 1 <= e ? text[(s + 1)..(e + 1)] : "";
            return name.Length > 0 && s >= 0 && text[s] == '@' ? name : null;
        }
        return null;
    }

    /// <summary>True when <paramref name="offset"/> sits inside a <c>@chord(…)</c>
    /// argument.</summary>
    /// <remarks>A <c>diagram(…)</c> item's words are an <c>@chord</c>'s (2026-09-28), so its
    /// parentheses offer the same chord symbols.</remarks>
    internal static bool IsInsideChordAnnotation(string text, int offset) =>
        string.Equals(AnnotationArgumentName(text, offset), "chord", StringComparison.Ordinal)
        || IsInsideShapeChordItem(text, offset);

    /// <summary>True when <paramref name="offset"/> sits inside a <c>diagram(…)</c> item's words:
    /// the nearest unclosed '(' on the line follows the bare word <c>chord</c>.</summary>
    internal static bool IsInsideShapeChordItem(string text, int offset)
    {
        for (int i = Math.Min(offset, text.Length) - 1; i >= 0; i--)
        {
            char c = text[i];
            if (c is ')' or '\n' or '\r')
                return false;
            if (c != '(')
                continue;
            int e = i - 1;
            while (e >= 0 && text[e] == ' ') e--;
            int s = e;
            while (s >= 0 && (char.IsLetterOrDigit(text[s]) || text[s] == '_')) s--;
            return s + 1 <= e && text[(s + 1)..(e + 1)] is "diagram" or "chord" && (s < 0 || text[s] != '@');
        }
        return false;
    }

    /// <summary>
    /// True when the cursor sits in the MUSIC of a percussion part: ascend the
    /// unmatched-brace chain from the cursor, skip voice { } wrappers, take the
    /// first named block as the part reference, and check that part's
    /// declaration for `clef percussion`.
    /// </summary>
    internal static bool IsInsidePercussionPartMusic(string text, int offset)
        => IsInsidePercussionPartMusic(text, offset, out _);

    /// <summary>
    /// True when the cursor sits in the music of a bowed string's part (an <c>instrument</c>
    /// violin, viola, cello or contrabass): its chord rows insert a double stop, two strings being
    /// all a bow sounds at once (owner's rule 2026-10-30). The part is the block's, by section
    /// (<c>section A { cello { … } }</c>) or by part (<c>part cello { section A { … } }</c>).
    /// </summary>
    internal static bool IsInsideBowedPartMusic(LilySharp.Core.Syntax.SyntaxTree tree, int offset)
    {
        var root = tree.GetRoot();
        string? part = null;
        foreach (var block in root.DescendantNodes<LilySharp.Core.Syntax.PartBlockSyntax>())
            if (block.Span.Start < offset && offset <= block.Span.Start + block.Span.Length)
                part = block.Name;
        if (part == null)
            foreach (var section in root.DescendantNodes<LilySharp.Core.Syntax.SectionDeclarationSyntax>())
                if (section.Parent is LilySharp.Core.Syntax.PartDeclarationSyntax owner
                    && section.Span.Start < offset && offset <= section.Span.Start + section.Span.Length)
                    part = owner.Name.Text;
        if (part == null)
            return false;
        var declaration = root.ChildNodes().OfType<LilySharp.Core.Syntax.PartDeclarationSyntax>().FirstOrDefault(p => p.Name.Text == part);
        return declaration != null
            && LilySharp.Core.Semantics.PartHeaderDefaults.Read(declaration).Preset is "violin" or "viola" or "cello" or "contrabass";
    }

    internal static bool IsInsidePercussionPartMusic(string text, int offset, out bool insideVoice)
    {
        insideVoice = false;
        int depth = 0;
        int end = Math.Min(offset, text.Length);
        var code = CodeMask(text, end); // ignore braces inside strings/comments
        for (int i = end - 1; i >= 0; i--)
        {
            if (!code[i]) continue;
            char ch = text[i];
            if (ch == '}') { depth++; continue; }
            if (ch != '{') continue;
            if (depth > 0) { depth--; continue; }

            // Word before this unmatched open brace
            int e = i - 1;
            while (e >= 0 && char.IsWhiteSpace(text[e])) e--;
            int s = e;
            while (s >= 0 && (char.IsLetterOrDigit(text[s]) || text[s] == '_')) s--;
            if (e < 0 || s == e) return false;
            string name = text[(s + 1)..(e + 1)];

            if (name.Equals("voice", StringComparison.OrdinalIgnoreCase))
            {
                insideVoice = true;
                continue; // ascend to the enclosing part block
            }

            // A drum chart is drum music wherever it stands — in a part or in a phrase — and
            // takes neither another chart nor a voice span inside it (Parser.Drums).
            if (name == "drums")
            {
                insideVoice = true;
                return true;
            }

            // Structural keywords: this is not a part-music block.
            if (name is "section" or "score" or "form" or "part" or "phrase" or "strokes"
                or "grandstaff" or "lyrics" or "chords" or "repeat" or "tuplet"
                or "grace" or "acciaccatura" or "appoggiatura" or "afterGrace")
                return false;

            if (PartIsPercussion(text, name))
                return true;
            // Not a percussion part's name: the word before a chart line's `{` (the line
            // before it, `drums { hats { …`, or its `up`/`down`) or a named voice — ascend.
            continue;
        }
        return false;
    }

    private static bool PartIsPercussion(string text, string partName)
    {
        // Locate `part <partName> {`, then extract the BALANCED body (up to its
        // matching close brace) instead of stopping at the first `}`. The old
        // `[^}]*` regex mis-detected a percussion part whose body has a nested
        // voice/section block BEFORE its `clef percussion` (the nested `}` cut
        // the body short). Brace matching ignores `{`/`}` inside strings/comments.
        int open = -1;
        foreach (Match h in DeclaredNameRegex().Matches(text))
            if (h.Groups[1].Value == "part" && h.Groups[2].Value == partName)
            { open = h.Index + h.Length - 1; break; } // index of the '{'
        if (open < 0) return false;
        var code = CodeMask(text, text.Length);
        int depth = 0, bodyEnd = text.Length;    // unclosed (mid-edit) → scan to end
        for (int i = open; i < text.Length; i++)
        {
            if (!code[i]) continue;
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) { bodyEnd = i; break; }
        }

        string body = text[(open + 1)..bodyEnd];
        return PercussionClefRegex().IsMatch(body);
    }

    /// <summary>Whether a bare annotation name takes the <c>.up</c> / <c>.down</c> qualifier:
    /// an articulation, a dynamic level, or a hairpin (<c>cresc</c> / <c>decresc</c> /
    /// <c>dim</c>) — the parser reads <c>@mp.up</c> and <c>@cresc.up</c> as it reads
    /// <c>@fermata.up</c> (Parser.Music, IsDynamicName).
    /// The dynamics were missing until 2026-10-11 (owner report: <c>@mp|</c> offered no
    /// placement while <c>@staccato|</c> did); the hairpins took none until 2026-11-11.</summary>
    internal static bool TakesPlacement(string name)
        => ArticulationRegistry.IsKnown(name) || LanguageVocabulary.IsDynamicLevel(name)
            || LanguageVocabulary.IsHairpinName(name);

    /// <summary>
    /// True when <paramref name="offset"/> sits right after a complete articulation
    /// name or its '.', so the '.up'/'.down' placement qualifier fits:
    /// '@fermata|', '@fermata.|', '@fermata.d|'. Only the char immediately before
    /// the cursor is inspected — a trailing space means the user moved on.
    /// </summary>
    private static bool IsArticulationPlacementContext(string text, int offset)
    {
        int i = offset - 1;
        if (i < 0) return false;

        // '@name.<partial>' — skip a partial placement word ('u', 'do', …) to the dot.
        int j = i;
        while (j >= 0 && char.IsLetter(text[j])) j--;
        if (j >= 0 && text[j] == '.')
        {
            int nameEnd = j - 1;
            int k = nameEnd;
            while (k >= 0 && (char.IsLetterOrDigit(text[k]) || text[k] == '-')) k--;
            return k >= 0 && text[k] == '@' && nameEnd > k
                && TakesPlacement(text.Substring(k + 1, nameEnd - k));
        }

        // '@name|' — cursor right after a COMPLETE articulation name (no dot, no
        // space). A partial name ('@ferm') is not IsKnown, so the '@' list keeps
        // showing until the name completes.
        if (char.IsLetter(text[i]))
        {
            int k = i;
            while (k >= 0 && (char.IsLetterOrDigit(text[k]) || text[k] == '-')) k--;
            return k >= 0 && text[k] == '@'
                && TakesPlacement(text.Substring(k + 1, i - k));
        }
        return false;
    }

    /// <summary>
    /// The value annotation whose argument the caret sits right after, when that
    /// annotation takes the '.up' / '.down' placement there
    /// (<see cref="LanguageVocabulary.AnnotationTakesPlacementAfterArgument"/>):
    /// <c>@todo("memo")|</c>, <c>@todo("memo").|</c>, <c>@todo("memo").do|</c> give
    /// <c>todo</c>. Otherwise null — also for a trailing space (the user moved on), a
    /// word glued to the ')' without a dot, and an argument the parser would not read
    /// as one (a '(' after a space is a slur).
    /// </summary>
    /// <remarks>
    /// The argument is a memo, so it may hold ')' and '@' of its own
    /// (<c>@todo("see @text(x) in bar 3")</c>): the '@' is found by reading each
    /// candidate's argument FORWARD, past quoted strings, and taking the one whose list
    /// closes at this ')'. Only the caret's line is read — an argument never spans lines.
    /// </remarks>
    internal static string? ValueAnnotationBeforePlacement(string text, int offset)
    {
        int last = Math.Min(offset, text.Length) - 1;
        int j = last;
        while (j >= 0 && char.IsLetter(text[j])) j--;
        int close;
        if (j >= 0 && text[j] == '.') close = j - 1;   // '…).' or '…).do'
        else if (j == last) close = last;               // '…)' with nothing after it
        else return null;                               // '…)do' — not a placement
        if (close < 0 || text[close] != ')') return null;

        int lineStart = close;
        while (lineStart > 0 && text[lineStart - 1] is not ('\n' or '\r')) lineStart--;
        for (int at = close - 1; at >= lineStart; at--)
        {
            if (text[at] != '@') continue;
            int open = at + 1;
            while (open < close && char.IsLetter(text[open])) open++;
            if (open == at + 1 || text[open] != '(' || ArgumentListEnd(text, open, close) != close)
                continue;
            string name = text[(at + 1)..open];
            // `@todo( d e)` is the slur that starts on the note, not an argument (the
            // parser's rule for a name whose argument is optional).
            if (LanguageVocabulary.AnnotationArgumentIsOptional(name)
                && (char.IsWhiteSpace(text[open + 1]) || text[open + 1] is '~' or '@' or '['))
                return null;
            return LanguageVocabulary.AnnotationTakesPlacementAfterArgument(name) ? name : null;
        }
        return null;
    }

    /// <summary>The ')' that closes the argument list opened at <paramref name="open"/>,
    /// read no further than <paramref name="limit"/>, skipping quoted strings (with their
    /// <c>\"</c> escapes); -1 when it does not close by then.</summary>
    private static int ArgumentListEnd(string text, int open, int limit)
    {
        for (int k = open + 1; k <= limit; k++)
        {
            if (text[k] == '"')
            {
                for (k++; k <= limit && text[k] != '"'; k++)
                    if (text[k] == '\\') k++;
                if (k > limit) return -1;
            }
            else if (text[k] == ')')
                return k;
        }
        return -1;
    }

    /// <summary>
    /// True when the caret has already passed a placement dot — <c>@trill.</c>,
    /// <c>@trill.d</c>. There the annotation name is settled and only up/down can
    /// follow; before the dot (<c>@trill</c>) it is merely one possible
    /// continuation among the names still matching.
    /// </summary>
    private static bool AfterPlacementDot(string text, int offset)
    {
        int j = Math.Min(offset, text.Length) - 1;
        while (j >= 0 && char.IsLetter(text[j])) j--;
        return j >= 0 && text[j] == '.';
    }

    /// <summary>
    /// True when the <c>@</c> being completed is attached to a chord or a
    /// <c>&lt;&lt; &gt;&gt;</c> arpeggio (the nearest char before it, past any
    /// duration/tremolo like <c>&gt;4</c> / <c>&gt;4:8</c>, is <c>&gt;</c>). A bare
    /// <c>@chord</c> there auto-derives the symbol, so it is offered WITHOUT the
    /// <c>(…)</c> the note form needs.
    /// </summary>
    internal static bool AtFollowsChord(string text, int offset)
        => ChordCloseBeforeAt(text, offset) >= 0;

    /// <summary>The offset of the closing <c>&gt;</c> of the chord/arpeggio the
    /// <c>@</c> at/behind <paramref name="offset"/> attaches to, or -1.</summary>
    private static int ChordCloseBeforeAt(string text, int offset)
    {
        int i = offset - 1;
        while (i >= 0 && char.IsWhiteSpace(text[i])) i--;
        // Skip a partial annotation word already typed after '@' (e.g. '@cho').
        if (i >= 0 && text[i] != '@')
            while (i >= 0 && (char.IsLetterOrDigit(text[i]) || text[i] == '-')) i--;
        if (i < 0 || text[i] != '@') return -1;
        int j = i - 1;
        // The duration (and a :N tremolo) sit between the '>' and the '@'.
        while (j >= 0 && (char.IsWhiteSpace(text[j]) || char.IsDigit(text[j])
            || text[j] == '.' || text[j] == ':')) j--;
        return j >= 0 && text[j] == '>' ? j : -1;
    }

    /// <summary>
    /// Whether the chord/arpeggio before the <c>@</c> will auto-name under a bare
    /// <c>@chord</c>. The same stance as AnnotationNameValidator.CanNameChord: only
    /// pure named-pitch members are checked (key-independent); degrees or anything
    /// this textual scan can't read are assumed nameable (the collector's call).
    /// </summary>
    internal static bool GroupBeforeAtAutoNames(string text, int offset)
    {
        int j = ChordCloseBeforeAt(text, offset);
        if (j < 0) return true;
        // The group body: between this '>' (an arpeggio's '>>' starts one char
        // earlier) and its matching '<', bounded by the measure.
        int close = j > 0 && text[j - 1] == '>' ? j - 1 : j;
        int open = -1, depth = 0;
        for (int k = close - 1; k >= 0; k--)
        {
            char c = text[k];
            if (c == '|' || c == '{' || c == '}') break;
            if (c == '>') depth++;
            else if (c == '<')
            {
                if (depth > 0) depth--;
                else { open = k; break; }
            }
        }
        if (open < 0) return true;

        // Tokenize the members; nested chord brackets dissolve (their pitches
        // count like any member's).
        var body = text.Substring(open + 1, close - open - 1).Replace('<', ' ').Replace('>', ' ');
        int rootStep = -1, rootAlter = 0;
        var pcs = new System.Collections.Generic.List<int>();
        foreach (var token in body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var m = ChordMemberPitchRegex().Match(token);
            if (m.Success)
            {
                int step = LilySharp.Core.Semantics.RelativeOctave.StepIndex(m.Groups[1].Value[0]);
                int alter = m.Groups[2].Value switch
                { "is" => 1, "isis" => 2, "es" => -1, "eses" => -2, _ => 0 };
                if (rootStep < 0) { rootStep = step; rootAlter = alter; }
                pcs.Add(LilySharp.Core.Semantics.RelativeOctave.StepSemitoneOf(step) + alter);
                continue;
            }
            if (token is "r" or "s" or "R") continue;              // a rest is a gap
            return true; // a degree (key-dependent) or unreadable — don't second-guess
        }
        if (rootStep < 0) return true; // nothing to derive from
        return LilySharp.Core.Music.ChordStructure.TryRecognize(rootStep, rootAlter, pcs, out _);
    }

    /// <summary>On a top-level <c>check</c> line, how many words after <c>check</c> are written
    /// whole before the caret (0: the rule is being typed) — or null off such a line.</summary>
    internal static int? CheckLineWordsBeforeCaret(string text, int offset)
    {
        int end = Math.Min(offset, text.Length);
        int lineStart = text.LastIndexOf('\n', Math.Max(0, end - 1)) + 1;
        var m = ContextCheckLineRegex().Match(text[lineStart..end]);
        if (!m.Success)
            return null;
        string rest = m.Groups["rest"].Value;
        int words = rest.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Length;
        return rest.Length == 0 || char.IsWhiteSpace(rest[^1]) ? words : words - 1;
    }

    [GeneratedRegex(@"^[ \t]*" + LilySharp.Core.Semantics.CheckPragma.Keyword + @"[ \t]+(?<rest>.*)$")]
    private static partial Regex ContextCheckLineRegex();

    /// <summary>
    /// The annotation name typed so far after the '@' (or a span end's '@!') — "ill" for
    /// <c>c4@ill|</c>, "ri" for <c>c4@!ri|</c>, "" right after the trigger. Letters and digits
    /// only, so a preceding note or duration is not swept in.
    /// </summary>
    internal static string PartialAnnotationName(string text, int offset)
    {
        int end = Math.Min(offset, text.Length);
        int start = end;
        while (start > 0 && char.IsLetterOrDigit(text[start - 1]))
            start--;
        bool afterAt = start > 0 && (text[start - 1] == '@'
            || (text[start - 1] == '!' && start > 1 && text[start - 2] == '@'));
        return afterAt ? text[start..end] : "";
    }

}
