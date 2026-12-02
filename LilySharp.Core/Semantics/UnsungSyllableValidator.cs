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

using System;
using System.Collections.Generic;
using System.Linq;
using LilySharp.Core.Music;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>
/// LYS4087: a syllable a <c>singer</c> line sings in JAPANESE that a voice singing kana cannot
/// sing — a word in Latin letters not in <see cref="LatinKana"/>'s table, a kanji with no reading —
/// at the syllable, with the way to fix it (a reading, <c>Wheee[うぃー]</c>). The voice rests on its
/// note and sings the rest (<c>Midi.SungVoices</c>).
/// </summary>
/// <remarks>
/// Orecchiante's request 29 (2026-11-27; owner: "when the lyrics keep the voice from being made,
/// put the error on the lyrics line"): until then the engine refused the whole part, and why was
/// in the output's log. An ERROR, as the owner asked: what is written will not be heard. Asked only
/// of words a singer line sings (<see cref="LyricSinger.LinesOf"/>) whose language is Japanese
/// (<see cref="LyricSinger.SungLanguageReaderOf"/>): printed words are nobody's to sing, and a
/// voice of another language reads its own letters. A reading that is not kana is LYS4037's.
/// </remarks>
internal sealed class UnsungSyllableValidator : ISemanticValidator
{
    private readonly DiagnosticBag _diagnostics = new();

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics.ToList();

    public void Validate(SyntaxTree tree)
    {
        var root = tree.GetRoot();
        var lines = LyricSinger.LinesOf(root);
        if (lines.Count == 0)
            return;
        var languageOf = LyricSinger.SungLanguageReaderOf(root);
        // The words each score sings: a line with no `sings` sings what the score shows under its part (LyricSinger.LinesFor).
        var sungLines = lines.Concat(RenderSpecParser.FindAll(root).SelectMany(spec => LyricSinger.LinesFor(root, spec)));
        var tracks = sungLines.Where(l => languageOf(l) == LyricLanguage.DefaultCode).Select(l => l.Track).ToHashSet(StringComparer.Ordinal);
        if (tracks.Count == 0)
            return;
        foreach (var block in root.DescendantNodes<LyricsBlockSyntax>())
        {
            if (!tracks.Contains(block.VoiceName ?? ""))
                continue;
            foreach (var node in block.DescendantNodes())
            {
                if (node.Kind != SyntaxKind.LyricSyllable || node.GetChild(0) is not SyntaxTokenNode token)
                    continue;
                var word = LyricSyllableReader.Read(node);
                if (word.Role is not (LyricSyllableReader.Marker.Syllable or LyricSyllableReader.Marker.HyphenWord) || word.Text.Length == 0)
                    continue;
                string sung = word.Sung ?? word.Text;
                if (LatinKana.Sung(sung, out _) != null || word.Sung != null && LyricReading.Readings(token.Text).Any(r => !LyricReading.IsKana(r)))
                    continue;       // sung; or a reading that is not kana, which LYS4037 says
                _diagnostics.Error(token.Span, DiagnosticCodes.UnsungSyllable,
                    $"a Japanese voice cannot sing '{word.Text}' — it sings kana; write its reading, e.g. {word.Text}[かな]. "
                    + "Until then the voice rests on this note and sings the rest");
            }
        }
    }
}
