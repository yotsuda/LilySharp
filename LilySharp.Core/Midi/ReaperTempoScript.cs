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
using System.Text;

namespace LilySharp.Core.Midi;

/// <summary>
/// The tempo map for a DAW (<see cref="TempoMapForDaw"/>) as a REAPER script (ReaScript, Lua) that
/// writes it into the project open in REAPER — docs/daw-tempo-map-design.md §4 step 4 (owner's
/// choice 2026-11-29: "1 からやって"). Run in REAPER (Actions › ReaScript › Run…), or handed to the
/// running REAPER (<c>reaper.exe -nonewinst FILE.lua</c>), it needs no import dialog: REAPER's leaves
/// the tempo map and the markers off. LILYSHARP-OWN: LilyPond writes nothing for a DAW.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Every place is in quarter notes from the start — the coordinate Lily# and a DAW share
/// (§3) — and REAPER turns it into its time by the map as the script builds it
/// (<c>TimeMap_QNToTime_abs</c>). The project's tempo and meter markers are all replaced by the
/// piece's: each change of tempo or meter is one marker (a REAPER marker sets both: the tempo in force
/// goes with a meter change, and a meter goes only where it changes), placed in order from the
/// start.</item>
/// <item>The sections' markers (and <c>End</c>) are added; the ones a run of a Lily# script added
/// before are taken away first — their numbers and names are kept in the project
/// (<c>SetProjExtState</c>, <see cref="ExtSection"/>), and a marker goes only when both still match
/// — and every other marker of the project is left alone. So the script can be run again after the
/// score changed.</item>
/// <item>One undo point: REAPER's Undo takes the whole map back.</item>
/// <item>It writes the ACTIVE project tab, and says so in REAPER's console (which waits for nothing):
/// the piece, the project, how many markers (owner's report 2026-11-29: run on another tab than the one
/// looked at, it seemed to do nothing).</item>
/// </list>
/// </remarks>
public static class ReaperTempoScript
{
    /// <summary>Where the script keeps, in the project, the markers it added.</summary>
    public const string ExtSection = "LilySharp", ExtKey = "markers";

    /// <summary>The script for <paramref name="map"/> (one track: the tempo map); <paramref name="title"/>
    /// names the piece in the script's first line and its undo point.</summary>
    public static string Of(MidiFile map, string title)
    {
        var track = map.Tracks.Count > 0 ? map.Tracks[0] : new MidiTrack();
        // Places are quarter notes from the start (the coordinate Lily# and a DAW share, §3): REAPER
        // turns each into its time by its own map as the script builds it. Seconds rounded to the
        // millionth put a marker at a bar line a hair early, in the bar before (measured 2026-11-29).
        int tpq = map.TicksPerQuarterNote;
        double Q(int tick) => (double)tick / tpq;
        string N(double v) => v.ToString("0.#########", CultureInfo.InvariantCulture);

        // Each tick where the tempo or the meter changes: the tempo in force there, the meter if it changes.
        var tempos = track.TempoChanges.OrderBy(t => t.Tick).ToList();
        var meters = track.TimeSignatures.OrderBy(t => t.Tick).ToList();
        var ticks = tempos.Select(t => t.Tick).Concat(meters.Select(m => m.Tick)).Distinct().OrderBy(t => t).ToList();
        if (ticks.Count == 0 || ticks[0] != 0)
            ticks.Insert(0, 0);
        double BpmAt(int tick)
        {
            int us = tempos.LastOrDefault(t => t.Tick <= tick) is { MicrosecondsPerBeat: > 0 } t ? t.MicrosecondsPerBeat : 500000;
            return 60_000_000.0 / us;
        }

        var sb = new StringBuilder();
        string safeTitle = title.Replace("\r", " ").Replace("\n", " ");
        sb.Append("-- ").Append(safeTitle).Append(": the tempo map Lily# plays, for REAPER (written by Lily#).\n");
        sb.Append("-- Run it in REAPER (Actions > ReaScript > Run...) on the project to set: its tempo and meter markers\n");
        sb.Append("-- become the score's, and a marker stands at each section. Run it again after the score changed:\n");
        sb.Append("-- the markers it added before are replaced, every other marker is kept. Undo takes it all back.\n");
        sb.Append("local proj = 0\n");
        sb.Append("-- { quarter notes from the start, bpm, meter numerator (0: no change), denominator }\n");
        sb.Append("local tempo = {\n");
        foreach (int tick in ticks)
        {
            var meter = meters.FirstOrDefault(m => m.Tick == tick);
            bool changes = meters.Any(m => m.Tick == tick);
            sb.Append("  { ").Append(N(Q(tick))).Append(", ").Append(N(Math.Round(BpmAt(tick), 6)))
              .Append(", ").Append(changes ? meter.Numerator : 0).Append(", ").Append(changes ? meter.Denominator : 0).Append(" },\n");
        }
        sb.Append("}\n");
        sb.Append("-- { quarter notes from the start, name }\n");
        sb.Append("local markers = {\n");
        foreach (var (tick, text) in track.Markers.OrderBy(m => m.Tick))
            sb.Append("  { ").Append(N(Q(tick))).Append(", ").Append(LuaString(text)).Append(" },\n");
        sb.Append("}\n");
        sb.Append($$"""
            reaper.Undo_BeginBlock2(proj)
            reaper.PreventUIRefresh(1)
            -- The tempo map: every tempo / meter marker replaced.
            for i = reaper.CountTempoTimeSigMarkers(proj) - 1, 0, -1 do
              reaper.DeleteTempoTimeSigMarker(proj, i)
            end
            -- (in order from the start: each place turned into its time by the map so far)
            for _, t in ipairs(tempo) do
              reaper.SetTempoTimeSigMarker(proj, -1, reaper.TimeMap_QNToTime_abs(proj, t[1]), -1, -1, t[2], t[3], t[4], false)
            end
            -- The markers this script added before: their numbers and names are kept in the project, and a
            -- marker goes only when both still match (a marker of the user's own that took a freed number stays).
            local function markersNow()
              local all, i = {}, 0
              while true do
                local retval, isrgn, pos, _, name, number = reaper.EnumProjectMarkers3(proj, i)
                if retval == 0 then break end
                if not isrgn then all[#all + 1] = { pos = pos, name = name, number = number } end
                i = i + 1
              end
              return all
            end
            local _, kept = reaper.GetProjExtState(proj, "{{ExtSection}}", "{{ExtKey}}")
            local ours = {}
            for number, name in string.gmatch(kept or "", "(%d+)\t([^\n]*)\n") do ours[tonumber(number)] = name end
            for _, m in ipairs(markersNow()) do
              if ours[m.number] == m.name then reaper.DeleteProjectMarker(proj, m.number, false) end
            end
            local added = {}
            for _, m in ipairs(markers) do
              local pos = reaper.TimeMap_QNToTime_abs(proj, m[1])
              reaper.AddProjectMarker2(proj, false, pos, 0, m[2], -1, 0)
              added[#added + 1] = { pos = pos, name = m[2] }
            end
            -- (the numbers REAPER gave them: found by place and name)
            local record = {}
            for _, a in ipairs(added) do
              for _, m in ipairs(markersNow()) do
                if m.name == a.name and math.abs(m.pos - a.pos) < 1e-6 then record[#record + 1] = m.number .. "\t" .. m.name .. "\n"; break end
              end
            end
            reaper.SetProjExtState(proj, "{{ExtSection}}", "{{ExtKey}}", table.concat(record))
            reaper.PreventUIRefresh(-1)
            reaper.UpdateTimeline()
            reaper.Undo_EndBlock2(proj, {{LuaString("Lily#: tempo map of " + safeTitle)}}, -1)
            -- Said in REAPER's console (a window that waits for nothing): what was written, and into which
            -- project - the active tab is the one written, and an unnoticed tab looked like nothing done.
            local _, where = reaper.EnumProjects(-1, "")
            reaper.ShowConsoleMsg({{LuaString("Lily#: the tempo map of " + safeTitle + " is written into ")}} .. ((where ~= "" and where) or "the unsaved project")
              .. " - " .. #tempo .. " tempo / meter marker(s), " .. #markers .. " section marker(s). Undo takes it back.\n")

            """);
        return sb.ToString();
    }

    /// <summary>A Lua string literal of <paramref name="text"/>: quotes, backslashes and control
    /// characters escaped; the rest as it is (the file is UTF-8, as REAPER reads it).</summary>
    internal static string LuaString(string text)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in text)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                default:
                    if (c < ' ') sb.Append('\\').Append(((int)c).ToString("000", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }
}
