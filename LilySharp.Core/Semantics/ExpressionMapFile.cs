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

using System.Globalization;
using System.Xml.Linq;

namespace LilySharp.Core.Semantics;

/// <summary>
/// A Cubase expression map (<c>.expressionmap</c>) read as an expression map's sounds (owner's decision 2026-12-01: read the maps
/// users already have; Suonatore docs/expression-design.md §5.5, measured on 76 public maps). The XML: an <c>InstrumentMap</c>
/// whose <c>slots</c> are <c>PSoundSlot</c>s, each with the articulations that call it up (<c>sv</c>: <c>USlotVisuals</c>, inline
/// or an <c>item</c> naming one of <c>slotvisuals</c> by its ID — Cubase 15's form), the MIDI it sends
/// (<c>action</c>/<c>midiMessages</c>: <c>POutputEvent</c> status, data1, data2) and the channel it moves the notes to (-1: none).
/// </summary>
/// <remarks>
/// An articulation is matched to a Lily# technique by Cubase 15's <c>techniqueID</c> (<c>pt.staccato</c>), else by its
/// description, else by its text (<see cref="ExpressionMaps.TechniqueOfLibraryName"/>); one that matches none is the library's,
/// called up by <c>@tech("…")</c> with its description (or text, or the slot's name). Not read: the remote keys (what Cubase
/// plays the map from), the note changers (velocity, length and pitch factors — all 1 in the 76 measured), the groups (a slot's
/// articulations are matched together whatever their groups), Cubase 15's off-messages and pre-delay.
/// </remarks>
public static class ExpressionMapFile
{
    /// <summary>The sounds of the map in <paramref name="xml"/>, in its order; null (and the problem) when it is not one.</summary>
    public static IReadOnlyList<MapSlot>? Read(string xml, out string? problem)
    {
        problem = null;
        XDocument doc;
        try { doc = XDocument.Parse(xml); }
        catch (Exception ex)
        {
            problem = "The expression map file is not XML: " + ex.Message;
            return null;
        }
        var root = doc.Root;
        if (root?.Name.LocalName != "InstrumentMap")
        {
            problem = "The file is no Cubase expression map (its root is not InstrumentMap).";
            return null;
        }
        var visualsById = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var v in Member(root, "slotvisuals").Descendants("obj").Where(o => (string?)o.Attribute("class") == "USlotVisuals"))
            if ((string?)v.Attribute("ID") is { } id)
                visualsById[id] = v;

        var slots = new List<MapSlot>();
        var list = Member(root, "slots").Elements("list").FirstOrDefault();
        foreach (var slot in list?.Elements("obj").Where(o => (string?)o.Attribute("class") == "PSoundSlot") ?? [])
        {
            var techniques = new List<string>();
            var library = new List<string>();
            var sv = slot.Elements("member").FirstOrDefault(m => (string?)m.Attribute("name") == "sv");
            foreach (var entry in sv?.Elements("list").Elements() ?? [])
            {
                var visual = entry.Name.LocalName == "item" && (string?)entry.Attribute("value") is { } id
                    ? visualsById.GetValueOrDefault(id)
                    : entry.Name.LocalName == "obj" ? entry : null;
                if (visual == null)
                    continue;
                string? techniqueId = Str(visual, "techniqueID");
                string description = Str(visual, "description") ?? "";
                string text = Str(visual, "text") ?? "";
                var lily = (techniqueId != null ? ExpressionMaps.TechniqueOfLibraryName(techniqueId) : null)
                    ?? ExpressionMaps.TechniqueOfLibraryName(description)
                    ?? ExpressionMaps.TechniqueOfLibraryName(text);
                if (lily != null)
                    techniques.Add(lily);
                else if ((description.Length > 0 ? description : text) is { Length: > 0 } own)
                    library.Add(own);
            }
            string name = slot.Elements("member").FirstOrDefault(m => (string?)m.Attribute("name") == "name")?
                .Elements("string").FirstOrDefault()?.Attribute("value")?.Value ?? "";
            // A slot with no articulation is called up by its name, if that is one of Lily#'s.
            if (techniques.Count == 0 && library.Count == 0 && name.Length > 0)
            {
                if (ExpressionMaps.TechniqueOfLibraryName(name) is { } byName)
                    techniques.Add(byName);
                else
                    library.Add(name);
            }

            var action = slot.Elements("obj").FirstOrDefault(o => (string?)o.Attribute("name") == "action");
            var actions = new List<MapAction>();
            foreach (var ev in action?.Elements("member").Where(m => (string?)m.Attribute("name") == "midiMessages")
                         .Descendants("obj").Where(o => (string?)o.Attribute("class") == "POutputEvent") ?? [])
            {
                int status = Int(ev, "status") ?? 0, d1 = Int(ev, "data1") ?? -1, d2 = Int(ev, "data2") ?? 0;
                int kind = status & 0xF0;
                if (d1 is < 0 or > 127 || kind is not (0x90 or 0xB0 or 0xC0))
                    continue;
                actions.Add(kind switch
                {
                    0x90 => MapAction.Key(d1, Math.Clamp(d2, 1, 127)),
                    0xB0 => MapAction.Cc(d1, Math.Clamp(d2, 0, 127)),
                    _ => MapAction.Program(d1),
                });
            }
            int? channel = action != null && Int(action, "channel") is int ch && ch is >= 0 and <= 15 ? ch : null;
            if (actions.Count == 0 && channel == null && techniques.Count + library.Count == 0)
                continue;
            slots.Add(new MapSlot(name.Length > 0 ? name : string.Join(" + ", techniques.Concat(library)),
                [.. techniques.Distinct()], library, actions, channel));
        }
        return slots;
    }

    private static XElement Member(XElement parent, string name) =>
        parent.Elements("member").FirstOrDefault(m => (string?)m.Attribute("name") == name) ?? new XElement("member");

    private static string? Str(XElement obj, string name) =>
        obj.Elements("string").FirstOrDefault(e => (string?)e.Attribute("name") == name)?.Attribute("value")?.Value;

    private static int? Int(XElement obj, string name) =>
        int.TryParse(obj.Elements("int").FirstOrDefault(e => (string?)e.Attribute("name") == name)?.Attribute("value")?.Value,
            NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;
}
