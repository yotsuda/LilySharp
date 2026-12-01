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

using System.Collections.Generic;
using System.Linq;
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// <c>expression "TARGET" [from "FILE.expressionmap"] { … }</c> — an expression map (owner's decisions 2026-12-01; Suonatore
/// docs/expression-design.md): the sounds of a VST3 instrument, each called up by a combination of techniques, and what it sends.
/// Read, checked, read from a Cubase map, and handed to the part whose <c>sound</c> it is for (LinkSongTests).
/// </summary>
[Trait("Category", "Unit")]
public class ExpressionMapTests
{
    private const string Body = "part vn { clef treble }\nsection A { vn { c''1 | } }\nform { A }\nscore { staff vn }\n";

    private static (SyntaxTree Tree, string[] Codes) Check(string maps)
    {
        var tree = SyntaxTree.Parse(maps + Body);
        return (tree, [.. tree.Diagnostics.Concat(SemanticValidation.Run(tree)).Select(d => d.Code)]);
    }

    private static ExpressionMap Map(string maps) => Assert.Single(ExpressionMaps.Of(Check(maps).Tree.GetRoot()));

    [Fact]
    public void AMap_IsRead_ItsDynamicsAndItsSounds()
    {
        var (tree, codes) = Check("expression \"HALion Sonic/Solo Violin\" {\n  dynamics cc 11\n  natural key 24\n  staccato key C0 vel 90\n"
            + "  harmonic key 30\n  pizz + conSord key E0 key F0\n  \"Leg Agile\" cc 32 40\n  colLegno program 5 channel 2\n}\n");
        Assert.Empty(codes);
        var map = Assert.Single(ExpressionMaps.Of(tree.GetRoot()));
        Assert.Equal(("HALion Sonic/Solo Violin", "cc 11"), (map.Target, map.Dynamics));
        Assert.Equal(6, map.Slots.Count);
        Assert.Equal([MapAction.Key(24)], map.Slots[0].Actions);
        // C0 is 24 (C3 = 60, as Steinberg's instruments show it), with its velocity.
        Assert.Equal([MapAction.Key(24, 90)], map.Slots[1].Actions);
        // '@harmonic' is the flageolet's other name: one technique.
        Assert.Equal(["flageolet"], map.Slots[2].Techniques);
        Assert.Equal(["pizz", "conSord"], map.Slots[3].Techniques);
        Assert.Equal([MapAction.Key(28), MapAction.Key(29)], map.Slots[3].Actions);
        Assert.Equal(["Leg Agile"], map.Slots[4].LibraryNames);
        Assert.Equal([MapAction.Cc(32, 40)], map.Slots[4].Actions);
        Assert.Equal([MapAction.Program(5)], map.Slots[5].Actions);
        Assert.Equal(1, map.Slots[5].Channel);
        Assert.Equal("velocity", Map("expression \"X\" { natural key 0 }\n").Dynamics);
    }

    [Fact]
    public void ASharpInAKeyswitchsName_IsNoStrayCharacter()
    {
        // Found 2026-12-01 (the owner's check): `key C#0` was "Unexpected character '#'", the book in error, and no instrument
        // loaded. A map's '#' is a note name's, as a chord table's is.
        var (tree, codes) = Check("expression \"X\" {\n  legato key C#0\n  staccato key Bb-1\n  tremolo key F#-2 vel 90\n}\n");
        Assert.Empty(codes);
        Assert.Equal([MapAction.Key(25), MapAction.Key(22), MapAction.Key(6, 90)], ExpressionMaps.Of(tree.GetRoot()).Single().Slots.SelectMany(s => s.Actions));
        // Outside a map a '#' is still refused.
        Assert.Contains(DiagnosticCodes.UnexpectedCharacter, Check("expression \"X\" { natural key 24 }\nC#\n").Codes);
    }

    [Theory]
    [InlineData("C3", 60)]
    [InlineData("C-2", 0)]
    [InlineData("C#-1", 13)]
    [InlineData("Bb2", 58)]
    [InlineData("G8", 127)]
    [InlineData("24", 24)]
    public void AKeyswitch_IsANumber_OrANoteName_WithC3At60(string written, int key)
    {
        Assert.Equal(key, ExpressionMaps.KeyNumber(written));
    }

    [Theory]
    [InlineData("expression { natural key 24 }\n", DiagnosticCodes.ExpressionNeedsATarget)]
    [InlineData("expression \"X\" { wobble key 24 }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { staccato key 128 }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { staccato key H2 }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { staccato 26 }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { staccato key 26 vel 0 }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { pizz cc 32 }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { pizz channel 17 }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { dynamics loud }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { staccato key 26  staccato key 27 }\n", DiagnosticCodes.ExpressionRowTwice)]
    [InlineData("expression \"X\" { staccato key 26 { } }\n", DiagnosticCodes.ExpressionRowBadWord)]
    public void WhatIsWrongInAMap_IsReported(string maps, string code)
    {
        Assert.Contains(code, Check(maps).Codes);
    }

    [Fact]
    public void TheMapForASound_IsTheSoundsOwn_ThenItsInstruments_TheFirstOfTwo()
    {
        var maps = ExpressionMaps.Of(Check(
            "expression \"HALion Sonic\" { natural key 1 }\nexpression \"HALion Sonic/Viola\" { natural key 2 }\nexpression \"HALion Sonic/Viola\" { natural key 3 }\n").Tree.GetRoot());
        Assert.Equal(2, ExpressionMaps.For(maps, "HALion Sonic/Viola")!.Slots.Single().Actions.Single().Data1);
        Assert.Equal(1, ExpressionMaps.For(maps, "HALion Sonic/Cello")!.Slots.Single().Actions.Single().Data1);
        Assert.Null(ExpressionMaps.For(maps, "Groove Agent SE/Kit"));
        Assert.Null(ExpressionMaps.For(maps, null));
    }

    [Fact]
    public void ANote_TakesTheSound_WhoseTechniquesAreAllOn_TheMostOfThem()
    {
        var map = Map("expression \"X\" { natural key 24  staccato key 26  pizz key 27  pizz + conSord key 28  \"Leg Agile\" key 29 }\n");
        int For(string? tech, params string[] on) => ExpressionMaps.SlotFor(map, new HashSet<string>(on), tech);
        Assert.Equal(0, For(null));
        Assert.Equal(1, For(null, "staccato"));
        Assert.Equal(2, For(null, "pizz"));
        Assert.Equal(3, For(null, "pizz", "conSord"));
        Assert.Equal(2, For(null, "pizz", "tenuto"));           // a technique the map does not have is passed over
        Assert.Equal(4, For("leg agile"));                     // a library's, its case and spacing aside
        Assert.Equal(0, For("Spiccato"));                      // a library's name the map does not have: natural
    }

    private const string OldMap = """
        <?xml version="1.0" encoding="utf-8"?>
        <InstrumentMap>
           <string name="name" value="Violin" wide="true"/>
           <member name="slotvisuals"><int name="ownership" value="1"/><list name="obj" type="obj"></list></member>
           <member name="slots">
              <int name="ownership" value="1"/>
              <list name="obj" type="obj">
                 <obj class="PSoundSlot" ID="1">
                    <obj class="PSlotMidiAction" name="action" ID="2">
                       <member name="midiMessages"><int name="ownership" value="1"/><list name="obj" type="obj">
                          <obj class="POutputEvent" ID="3"><int name="status" value="144"/><int name="data1" value="24"/><int name="data2" value="120"/></obj>
                       </list></member>
                       <int name="channel" value="-1"/>
                    </obj>
                    <member name="sv"><int name="ownership" value="2"/><list name="obj" type="obj">
                       <obj class="USlotVisuals" ID="4"><int name="articulationtype" value="1"/><string name="text" value="Long" wide="true"/><string name="description" value="Long" wide="true"/><int name="group" value="0"/></obj>
                    </list></member>
                    <member name="name"><string name="s" value="Long" wide="true"/></member>
                 </obj>
                 <obj class="PSoundSlot" ID="5">
                    <obj class="PSlotMidiAction" name="action" ID="6">
                       <member name="midiMessages"><int name="ownership" value="1"/><list name="obj" type="obj">
                          <obj class="POutputEvent" ID="7"><int name="status" value="144"/><int name="data1" value="26"/><int name="data2" value="100"/></obj>
                          <obj class="POutputEvent" ID="8"><int name="status" value="176"/><int name="data1" value="32"/><int name="data2" value="5"/></obj>
                       </list></member>
                       <int name="channel" value="1"/>
                    </obj>
                    <member name="sv"><int name="ownership" value="2"/><list name="obj" type="obj">
                       <obj class="USlotVisuals" ID="9"><int name="articulationtype" value="0"/><string name="text" value="" wide="true"/><string name="description" value="Staccato" wide="true"/><int name="group" value="0"/></obj>
                       <obj class="USlotVisuals" ID="10"><int name="articulationtype" value="1"/><string name="text" value="con sord." wide="true"/><string name="description" value="Con Sordino" wide="true"/><int name="group" value="1"/></obj>
                    </list></member>
                    <member name="name"><string name="s" value="Stacc Mute" wide="true"/></member>
                 </obj>
                 <obj class="PSoundSlot" ID="11">
                    <obj class="PSlotMidiAction" name="action" ID="12">
                       <member name="midiMessages"><int name="ownership" value="1"/><list name="obj" type="obj">
                          <obj class="POutputEvent" ID="13"><int name="status" value="144"/><int name="data1" value="27"/><int name="data2" value="120"/></obj>
                       </list></member>
                       <int name="channel" value="-1"/>
                    </obj>
                    <member name="sv"><int name="ownership" value="2"/><list name="obj" type="obj">
                       <obj class="USlotVisuals" ID="14"><string name="description" value="Leg Agile (Vel E R)" wide="true"/><int name="group" value="0"/></obj>
                    </list></member>
                    <member name="name"><string name="s" value="Leg Agile" wide="true"/></member>
                 </obj>
              </list>
           </member>
        </InstrumentMap>
        """;

    // Cubase 15's form: a slot names its articulations by ID, and an articulation carries a standard technique ID.
    private const string NewMap = """
        <?xml version="1.0" encoding="utf-8"?>
        <InstrumentMap>
           <string name="name" value="Basses" wide="true"/>
           <int name="fileVersion" value="2"/>
           <member name="slotvisuals"><int name="ownership" value="1"/><list name="obj" type="obj">
              <obj class="USlotVisuals" ID="100"><string name="text" value="" wide="true"/><string name="description" value="Short" wide="true"/><string name="techniqueID" value="pt.staccato"/></obj>
              <obj class="USlotVisuals" ID="101"><string name="text" value="Pizz / Legno" wide="true"/><string name="description" value="Pizz / Legno" wide="true"/><string name="techniqueID" value="pt.pizzicato"/></obj>
           </list></member>
           <member name="slots"><int name="ownership" value="1"/><list name="obj" type="obj">
              <obj class="PSoundSlot" ID="200">
                 <obj class="PSlotMidiAction" name="action" ID="201">
                    <int name="version" value="1500"/>
                    <member name="midiMessages"><int name="ownership" value="1"/><list name="obj" type="obj">
                       <obj class="POutputEvent" ID="202"><int name="status" value="144"/><int name="data1" value="83"/><int name="data2" value="120"/></obj>
                    </list></member>
                    <member name="offMidiMessages"></member>
                    <int name="channel" value="-1"/>
                 </obj>
                 <member name="sv"><int name="ownership" value="2"/><list name="obj" type="obj"><item value="100"/></list></member>
                 <member name="name"><string name="s" value="Short" wide="true"/></member>
              </obj>
              <obj class="PSoundSlot" ID="300">
                 <obj class="PSlotMidiAction" name="action" ID="301">
                    <member name="midiMessages"><int name="ownership" value="1"/><list name="obj" type="obj">
                       <obj class="POutputEvent" ID="302"><int name="status" value="192"/><int name="data1" value="4"/><int name="data2" value="0"/></obj>
                    </list></member>
                    <int name="channel" value="-1"/>
                 </obj>
                 <member name="sv"><int name="ownership" value="2"/><list name="obj" type="obj"><item value="101"/></list></member>
                 <member name="name"><string name="s" value="Pizz" wide="true"/></member>
              </obj>
           </list></member>
        </InstrumentMap>
        """;

    [Fact]
    public void ACubaseMap_IsRead_ItsSoundsMatchedToLilysTechniques()
    {
        var slots = ExpressionMapFile.Read(OldMap, out var problem)!;
        Assert.Null(problem);
        Assert.Equal(3, slots.Count);
        // "Long" is the natural playing; "Staccato" + "Con Sordino" a combination, with a controller and a channel.
        Assert.Equal(["natural"], slots[0].Techniques);
        Assert.Equal([MapAction.Key(24, 120)], slots[0].Actions);
        Assert.Equal(new[] { "staccato", "conSord" }, slots[1].Techniques);
        Assert.Equal([MapAction.Key(26, 100), MapAction.Cc(32, 5)], slots[1].Actions);
        Assert.Equal(1, slots[1].Channel);
        // A library's own name stays the library's: @tech("Leg Agile") calls it up.
        Assert.Empty(slots[2].Techniques);
        Assert.Equal(["Leg Agile (Vel E R)"], slots[2].LibraryNames);

        // Cubase 15: the standard IDs, and the articulations named by ID.
        var fresh = ExpressionMapFile.Read(NewMap, out problem)!;
        Assert.Null(problem);
        Assert.Equal(new[] { "staccato" }, fresh[0].Techniques);
        Assert.Equal(["pizz"], fresh[1].Techniques);
        Assert.Equal([MapAction.Program(4)], fresh[1].Actions);

        Assert.Null(ExpressionMapFile.Read("<Other/>", out problem));
        Assert.NotNull(problem);
    }

    [Fact]
    public void AMapFrom_ACubaseFile_TakesItsSounds_TheBlocksRowsOverThem()
    {
        var map = Map("expression \"X\" from \"Violin.expressionmap\" { staccato + conSord key 40  tremolo key 41 }\n");
        Assert.Equal("Violin.expressionmap", map.From);
        var whole = ExpressionMaps.WithFile(map, p => p == "Violin.expressionmap" ? OldMap : null, out var problem);
        Assert.Null(problem);
        Assert.Equal(["Long", "staccato + conSord", "Leg Agile", "tremolo"], whole.Slots.Select(s => s.Name));
        Assert.Equal(40, whole.Slots[1].Actions.Single().Data1);
        // Not found: said, the block's own kept.
        var lost = ExpressionMaps.WithFile(map, _ => null, out problem);
        Assert.Contains("not found", problem);
        Assert.Equal(2, lost.Slots.Count);
        // No block at all.
        Assert.Empty(Check("expression \"X\" from \"Violin.expressionmap\"\n").Codes);
    }

    [Fact]
    public void AMapFromACubaseFile_IsWrittenAsLilysOwnRows_AndReadsBackTheSame()
    {
        // Owner's decision 2026-12-01: a Cubase map brought into the book as rows one can read, not as its XML.
        var map = Map("expression \"X\" from \"Violin.expressionmap\" { dynamics cc 11  staccato + conSord key 40  tremolo key 41 }\n");
        var whole = ExpressionMaps.WithFile(map, _ => OldMap, out _) with { From = null };
        Assert.Equal("""
            expression "X" {
              dynamics cc 11
              natural key C0 vel 120   // Long
              staccato + conSord key E1
              "Leg Agile (Vel E R)" key D#0 vel 120
              tremolo key F1
            }
            """.Replace("\r\n", "\n"), ExpressionMaps.Write(whole));

        // Cubase 15's, with a channel, a program change, and a sound that sends nothing.
        var fresh = ExpressionMapFile.Read(NewMap, out _)!;
        var mute = new MapSlot("Normal", ["natural"], [], [], null);
        var moved = new MapSlot("Div", [], ["Divisi"], [], 2);
        var written = ExpressionMaps.Write(new ExpressionMap("Y", "velocity", [mute, .. fresh, moved, fresh[0]]));
        Assert.Equal("""
            expression "Y" {
              // natural: sends nothing (Normal)
              staccato key B4 vel 120   // Short
              pizz program 4
              "Divisi" channel 3   // Div
            }
            """.Replace("\r\n", "\n"), written);
        // Read back: the same sounds (the one that sends nothing aside, and the second of the same techniques).
        var back = Map(written + "\n");
        Assert.Equal(["staccato", "pizz", "\"Divisi\""], back.Slots.Select(s => s.Name));
        Assert.Equal(fresh[0].Actions, back.Slots[0].Actions);
        Assert.Equal(fresh[1].Actions, back.Slots[1].Actions);
        Assert.Equal(2, back.Slots[2].Channel);
        Assert.Empty(Check(written + "\n").Codes);
        Assert.Equal("C-2", ExpressionMaps.KeyName(0));
        Assert.Equal("G8", ExpressionMaps.KeyName(127));
    }

    [Fact]
    public void TheLightbulb_OnAMapFromAFile_WritesItsRowsOverIt()
    {
        var dir = System.IO.Directory.CreateTempSubdirectory("lys-map-");
        try
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir.FullName, "Basses.expressionmap"), NewMap);
            string text = "expression \"HALion Sonic\" from \"Basses.expressionmap\" { natural key C0 }\nexpression \"Other\" from \"None.expressionmap\"\n"
                + "part b { clef bass  sound \"HALion Sonic\" }\nsection A { b { c1 | } }\nform { A }\n";
            var server = new LilySharp.Lsp.LilySharpLanguageServer(System.IO.Stream.Null, System.IO.Stream.Null);
            var uri = new System.Uri(System.IO.Path.Combine(dir.FullName, "book.lys"));
            server.DidOpen(new LilySharp.Lsp.Protocol.DidOpenTextDocumentParams
            {
                TextDocument = new LilySharp.Lsp.Protocol.TextDocumentItem { Uri = uri, Text = text, LanguageId = "lilysharp", Version = 1 },
            });
            LilySharp.Lsp.Protocol.CodeAction? At(int offset)
            {
                var (l, c) = LilySharp.Lsp.LilySharpLanguageServer.GetLineAndCharacter(text, offset);
                return (server.GetCodeActions(new LilySharp.Lsp.Protocol.CodeActionParams
                {
                    TextDocument = new LilySharp.Lsp.Protocol.TextDocumentIdentifier { Uri = uri },
                    Range = new LilySharp.Lsp.Protocol.Range { Start = new LilySharp.Lsp.Protocol.Position(l, c), End = new LilySharp.Lsp.Protocol.Position(l, c) },
                }) ?? []).FirstOrDefault(a => a.Title.StartsWith("Write the map in Lily#", System.StringComparison.Ordinal));
            }
            var action = At(text.IndexOf("Basses", System.StringComparison.Ordinal));
            Assert.NotNull(action);
            var edit = Assert.Single(Assert.Single(action!.Edit!.Changes!).Value);
            Assert.Equal("""
                expression "HALion Sonic" {
                  staccato key B4 vel 120   // Short
                  pizz program 4
                  natural key C0
                }
                """.Replace("\r\n", "\n"), edit.NewText);
            Assert.Equal(0, edit.Range.Start.Line);
            Assert.Null(At(text.IndexOf("None", System.StringComparison.Ordinal)));   // (the file is not there)
            Assert.Null(At(text.IndexOf("part", System.StringComparison.Ordinal)));
        }
        finally
        {
            dir.Delete(true);
        }
    }
}
