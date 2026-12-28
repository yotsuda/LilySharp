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

using System.Reflection;
using LilySharp.Cli;
using LilySharp.Core.Export;
using LilySharp.Core.Midi;
using LilySharp.Core.MusicXml;
using LilySharp.Core.Pdf;
using LilySharp.Core.Png;
using LilySharp.Core.Syntax;

return Run(args);

static int Run(string[] args)
{
    // Global --verbose/--debug: print full stack traces on error. Stripped here so
    // the strict per-command parsers don't reject it as an unknown option.
    CliParser.TakeVerbose(ref args);

    // Handle empty args or global help
    if (args.Length == 0)
    {
        ShowHelp();
        return 0;
    }

    var first = args[0].ToLowerInvariant();

    // Global options
    if (first is "-h" or "--help")
    {
        ShowHelp();
        return 0;
    }

    if (first is "-V" or "--version")
    {
        // --json: for a program that calls lysc and checks it speaks what it reads
        // (`lysc timeline`/`notes`, SongReading.Protocol), as Lily# checks an OMR reader's.
        if (args.Skip(1).Contains("--json"))
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
            {
                version = VersionString(), protocol = SongReading.Protocol,
                linkVersion = LilySharp.Core.Playback.LinkSong.Version,
            }));
        else
            ShowVersion();
        return 0;
    }

    // ★ --batch <list>: run this same command over MANY files in ONE process. Taken and
    // stripped here, before the per-command parsers, for the same reason --verbose is:
    // it belongs to the RUN, not to the command, and every command gets it at once.
    var rest = args.Skip(1).ToArray();
    if (Batch.Take(ref rest) is { } list)
    {
        if (!Batch.TakeParallel(ref rest)) return 1;
        return Batch.Run(list, first, rest, Dispatch);
    }

    return Dispatch(first, rest);
}

// The command table, reached once per run normally and once per file under --batch.
static int Dispatch(string command, string[] args) => command switch
{
    "svg" => RunSvg(args),
    "pdf" => RunPdf(args),
    "png" => RunPng(args),
    "boxes" => RunBoxes(args),
    "midi" => RunMidi(args),
    "wav" => RunWav(args),
    "xml" => RunXml(args),
    "ly" => RunLy(args),
    "import" => RunImport(args),
    "vsqx" => RunVsqx(args),
    "lrc" => RunLrc(args),
    "octave" => RunOctave(args),
    "harmonize" => RunHarmonize(args),
    "check" => RunCheck(args),
    "review" => RunReview(args),
    "layout" => RunLayout(args),
    "shape" => RunShape(args),
    "timeline" => RunSong("timeline", args),
    "notes" => RunSong("notes", args),
    "link" => RunLink(args),
    "mcp" => WantsHelp(args) ? McpServer.ShowHelp() : McpServer.Run(Console.OpenStandardInput(), Console.OpenStandardOutput()),
    _ => UnknownCommand(command)
};

static void ShowHelp()
{
    Console.WriteLine($"Lily# {VersionString()} - Music notation compiler");
    Console.WriteLine("""

        Usage: lysc <command> [options] <input>
               lysc [options]

        Outputs are named for the input: song.lys writes song.svg for its unnamed
        score and song-<name>.svg for each other one, every score unless --score
        picks one. -d <folder> chooses where they go (default: the input's folder).

        Commands:
          svg        Convert to SVG (sheet music)
          pdf        Convert to PDF (sheet music)
          png        Convert to PNG (raster image)
          boxes      Write every drawn symbol's box as JSON (for OMR training data)
          midi       Convert to MIDI (audio)
          wav        Render to sound through a SoundFont (WAV)
          vsqx       Convert to VOCALOID sequence (vocal part + lyrics)
          lrc        Write the words as a timed lyrics file (LRC)

          xml        Convert to MusicXML
          ly         Convert to LilyPond (.ly) source
          import     Import MusicXML (.xml/.musicxml/.mxl), MIDI (.mid) or ABC (.abc) to a Lily# source file
          octave     Rewrite a Lily# file into absolute or relative octaves

          harmonize  Suggest a diatonic chord track for the melody (prints a chords part)
          check      Check syntax without output
          review     Review a piece as music: what works, and what to look at
          layout     Print a text summary of the layout (system/line breaks, bars per system)
          shape      Print the default chord diagram of chord names (lysc shape D Am7 --tuning guitar)
          timeline   Print the tempo, time and sections as played, as JSON (for a program keeping time)
          notes      Print every note as played, as JSON (for a program keeping time)
          link       Print the song a DAW or Suonatore plays, as JSON (the editor's link song)
          mcp       Serve Lily#'s tools for a language model, as an MCP server on stdio

        Global Options:
          -h, --help          Show this help
          -V, --version       Show version (--version --json: {"version", "protocol",
                              "linkVersion"}, the versions of what timeline and notes
                              write and of what link writes)
          --batch <list>      Run the command over every file in <list>, in ONE process
                              (- reads the list from standard input)
          -j, --parallel <n>  Engrave n files of the batch at once (0 = one per
                              processor). Sequential by default. Not for `pdf`.
                              ⚠️ Buys less than the core count: rendering serialises
                              on the shaping lock (svg 1.3x for 5x the CPU; ly 2.2x).
                              Several --batch PROCESSES scale better than one -j N.
          --verbose, --debug  Print full stack traces on error

        Examples:
          lysc svg score.lys                    # Output: score.svg (+ score-<name>.svg)
          lysc svg -d out score.lys             # The same, into out/
          lysc pdf score.lys                    # Output: score.pdf
          lysc midi score.lys                   # Output: score.mid
          lysc check score.lys                  # Syntax check only

        Batch: one command, many files, one process. The launch cost (~1 s, mostly font
        and JIT warm-up) is paid ONCE instead of per file, which is what makes a whole-
        corpus run practical. One file per line; '#' comments and blank lines are skipped;
        a TAB names the folder that file's outputs go to.

          lysc svg --batch books.txt            # each book -> its own .svg files
          lysc svg --batch books.txt -d out     # ...all into out/
          lysc svg --batch books.txt -j 0       # ...one per processor
          lysc check --batch books.txt          # syntax-check a whole corpus
          dir /b/s *.lys | lysc ly --batch -    # take the list from a pipe

          # books.txt
          score.lys                             # -> score.svg
          suite.lys<TAB>out                     # -> out/suite.svg, out/suite-<name>.svg

        A file that fails does not stop the rest — the run's exit code is non-zero if
        any file failed.

        Per-command help:
          lysc svg --help
          lysc pdf --help
          lysc midi --help
        """);
}

// --version says who owns the program and under what terms, in the shape the GNU
// tools use. Nothing in the GPL forces a CLI to print this, but it is how a user
// who only ever receives a binary learns they may redistribute it and that it
// comes with no warranty.
static void ShowVersion()
{
    Console.WriteLine($"""
        lysc {VersionString()}
        Copyright (C) 2025-2026 Yoshifumi Tsuda
        License GPLv3+: GNU GPL version 3 or later <https://gnu.org/licenses/gpl.html>.
        This is free software: you are free to change and redistribute it.
        There is NO WARRANTY, to the extent permitted by law.

        Contains code ported from LilyPond (GPLv3+), and bundles third-party
        components under GPL-compatible licenses; see THIRD-PARTY-NOTICES.md.
        Source: <https://github.com/yotsuda/LilySharp>
        """);
}

// The version comes from <Version> in Directory.Build.props, which every project
// inherits, so lysc, the language server and the packages always report the same
// number. The build stamps the informational version with a "+<commit sha>"
// suffix; that is build provenance, not the version a user reports in a bug, so
// it is cut here. (The language server still reports the stamped string over
// lilysharp/version, where it exists precisely to identify a deployed build.)
static string VersionString()
{
    var informational = Assembly.GetExecutingAssembly()
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
        ?.InformationalVersion ?? "unknown";

    var plus = informational.IndexOf('+');
    return plus < 0 ? informational : informational[..plus];
}

static int UnknownCommand(string command)
{
    Console.Error.WriteLine($"Error: Unknown command '{command}'");
    Console.Error.WriteLine("Run 'lysc --help' for usage.");
    return 1;
}

// Prints an option-parsing error with the standard "Run 'lysc <cmd> --help'"
// footer. One place for the per-command error footer that used to be inlined ~10x.
static int OptionError(string message, string command)
{
    Console.Error.WriteLine($"Error: {message}");
    Console.Error.WriteLine($"Run 'lysc {command} --help' for usage.");
    return 1;
}

static bool WantsHelp(string[] args) => args.Contains("-h") || args.Contains("--help");

// ============ SVG Command ============

static int RunSvg(string[] args)
{
    if (WantsHelp(args))
    {
        ShowSvgHelp();
        return 0;
    }

    var r = OutputOptions()
        .Value("score", "--score requires a score name", "--score")
        .Flag("no-embed-font", "--no-embed-font", "-n")
        .Flag("combined", "--combined")
        .Flag("todo", "--todo")
        .Value("set", "--set requires KEY=VALUE", "--set")
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "svg");
    var settings = PaperOverridesOf(r, out var setError);
    if (setError != null) return OptionError("--set: " + setError, "svg");

    bool embedFont = !r.Has("no-embed-font");
    if (r.Has("combined"))
    {
        if (r.Get("score") != null)
            return OptionError("--combined and --score are mutually exclusive.", "svg");
        var (input, dir, error) = ResolveOutputs(r);
        if (error != null) return OptionError(error, "svg");
        return ExecuteSvgCombined(input!, OutputPathFor(input!, dir!, ".svg"), embedFont, settings, r.Has("todo"));
    }
    var options = new ExportOptions { EmbedFont = embedFont, PaperOverrides = settings, TodoMarks = r.Has("todo") };
    return RunScoreOutputs("svg", r, ".svg",
        (tree, output) => Report(ScoreExport.Write(tree, "svg", output.Path, output.Score, options)));
}

static void ShowSvgHelp()
{
    Console.WriteLine("""
        Convert Lily# source to SVG

        Usage: lysc svg [options] <input.lys>

        Writes every score of the file: <input>.svg for the unnamed score and
        <input>-<name>.svg for each other one (score tab -> song-tab.svg).

        Options:
          -d, --out-dir <folder> Write into this folder (default: the input's folder)
          --score <name>         Write only the named score          --todo                 Draw the @todo marks as the preview shows them (red rings, memos)
          -n, --no-embed-font    Don't embed font (smaller file, requires font installed)
          --combined             Stack every score into ONE <input>.svg (like a \book)
          --set <KEY=VALUE>      Override a paper or layout value (repeatable): spacingIncrement=1.6,
                                 staffStaffSpacing.basicDistance=9, leftMargin=20mm, raggedRight=false,
                                 systemsPerPage=4, staffSpace=1.5mm, Stem.thickness=1.5 (CLI_REFERENCE)
          -h, --help             Show this help

        Examples:
          lysc svg score.lys
          lysc svg -d out score.lys
          lysc svg --score tab score.lys
          lysc svg score.lys --no-embed-font
          lysc svg --combined multi-movement.lys
        """);
}

// The combined stack draws with the options a score's export uses (ScoreExport, one home).
static LilySharp.Core.Svg.Renderer.SvgRenderOptions MakeSvgOptions(bool embedFont, LilySharp.Core.Semantics.PaperOverrides? settings,
    bool todoMarks = false)
    => ScoreExport.SvgOptions(embedFont, settings, todoMarks: todoMarks);

// `--set KEY=VALUE` (repeatable, svg/png/pdf): paper values over the file's (PaperOverrides —
// LilySharp-Omr's training data engraves one piece many ways without rewriting it). Null when
// none is given; error says which setting does not read.
static LilySharp.Core.Semantics.PaperOverrides? PaperOverridesOf(CliParser.Result r, out string? error)
{
    error = null;
    var all = r.GetAll("set");
    return all.Count == 0 ? null : LilySharp.Core.Semantics.PaperOverrides.Parse(all, out error);
}

// The generators deliberately fall back to the FIRST score for an unknown
// name (the LSP preview needs that after a rename) — on the command line a
// typo must fail loudly instead of silently rendering the wrong score.
static bool ValidateScoreName(LilySharp.Core.Syntax.SyntaxTree tree, string? scoreName)
{
    if (string.IsNullOrEmpty(scoreName))
        return true;
    if (LilySharp.Core.Svg.Collector.RenderSpecParser.FindByName(tree, scoreName) != null)
        return true;
    var names = LilySharp.Core.Svg.Collector.RenderSpecParser.FindAll(tree)
        .Select(s => s.Name)
        .Where(n => !string.IsNullOrEmpty(n))
        .ToList();
    Console.Error.WriteLine($"Error: no score named '{scoreName}'.");
    if (names.Count > 0)
        Console.Error.WriteLine($"Available scores: {string.Join(", ", names)}");
    return false;
}

// LILYPOND-REF: lily/book.cc — a \book stacks every \score into one document.
static int ExecuteSvgCombined(string inputPath, string outputPath, bool embedFont,
    LilySharp.Core.Semantics.PaperOverrides? settings, bool todoMarks) =>
    RunOutputCommand(inputPath, null, tree =>
    {
        var svg = LilySharp.Core.Svg.SvgGenerator.GenerateMultiMovement(tree, MakeSvgOptions(embedFont, settings, todoMarks));
        File.WriteAllText(outputPath, svg);
        Console.WriteLine($"Created: {outputPath}");
        return 0;
    });

// ============ PDF Command ============

static int RunPdf(string[] args)
{
    if (WantsHelp(args))
    {
        ShowPdfHelp();
        return 0;
    }

    var r = OutputOptions()
        .Value("score", "--score requires a score name", "--score")
        .Flag("todo", "--todo")
        .Value("set", "--set requires KEY=VALUE", "--set")
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "pdf");
    var settings = PaperOverridesOf(r, out var setError);
    if (setError != null) return OptionError("--set: " + setError, "pdf");
    var pdfOptions = new ExportOptions { PaperOverrides = settings, TodoMarks = r.Has("todo") };

    return RunScoreOutputs("pdf", r, ".pdf",
        (tree, output) => Report(ScoreExport.Write(tree, "pdf", output.Path, output.Score, pdfOptions)));
}

static void ShowPdfHelp()
{
    Console.WriteLine("""
        Convert Lily# source to PDF

        Usage: lysc pdf [options] <input.lys>

        Writes every score of the file: <input>.pdf for the unnamed score and
        <input>-<name>.pdf for each other one.

        Options:
          -d, --out-dir <folder> Write into this folder (default: the input's folder)
          --score <name>         Write only the named score          --todo                 Draw the @todo marks as the preview shows them (red rings, memos)
          --set <KEY=VALUE>      Override a paper or layout value (repeatable): spacingIncrement=1.6,
                                 staffStaffSpacing.basicDistance=9, leftMargin=20mm, raggedRight=false,
                                 systemsPerPage=4, staffSpace=1.5mm, Stem.thickness=1.5 (CLI_REFERENCE)
          -h, --help             Show this help

        Examples:
          lysc pdf score.lys
          lysc pdf -d out score.lys
          lysc pdf --score tab score.lys
        """);
}

// ============ Boxes Command ============

// LilySharp-Omr's proposal of 2026-10-02, P5: every drawn symbol's ink box, page by page.
static int RunBoxes(string[] args)
{
    if (WantsHelp(args))
    {
        ShowBoxesHelp();
        return 0;
    }

    var r = OutputOptions()
        .Value("score", "--score requires a score name", "--score")
        .Value("set", "--set requires KEY=VALUE", "--set")
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "boxes");
    var settings = PaperOverridesOf(r, out var setError);
    if (setError != null) return OptionError("--set: " + setError, "boxes");
    var options = new ExportOptions { PaperOverrides = settings };
    return RunScoreOutputs("boxes", r, ".boxes.json",
        (tree, output) => Report(ScoreExport.Write(tree, "boxes", output.Path, output.Score, options)));
}

static void ShowBoxesHelp()
{
    Console.WriteLine("""
        Write every drawn symbol's box as JSON

        Usage: lysc boxes [options] <input.lys>

        Writes <input>.boxes.json for the unnamed score and <input>-<name>.boxes.json for
        each other one: per page, every symbol the SVG/PNG draws — its kind (notehead,
        stem, staffLine, tie, lyric, ...), its ink box in staff spaces (origin top-left,
        Y down), its source offset (data-pos) and staff — and each bar's printed number
        and box. Takes the same --set as svg/png, so the boxes match those pictures.

        Options:
          -d, --out-dir <folder> Write into this folder (default: the input's folder)
          --score <name>         Write only the named score
          --set <KEY=VALUE>      Override a paper or layout value (repeatable), as for svg/png
          -h, --help             Show this help

        Examples:
          lysc boxes song.lys
          lysc boxes --set systemsPerPage=4 song.lys
        """);
}

static int RunPng(string[] args)
{
    if (WantsHelp(args))
    {
        ShowPngHelp();
        return 0;
    }

    var r = OutputOptions()
        .Value("score", "--score requires a score name", "--score")
        .Value("scale", "--scale requires a number", "--scale")
        .Flag("crop", "--crop")
        .Flag("todo", "--todo")
        .Value("set", "--set requires KEY=VALUE", "--set")
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "png");
    var settings = PaperOverridesOf(r, out var setError);
    if (setError != null) return OptionError("--set: " + setError, "png");

    float scale = 2.0f;
    if (r.Get("scale") is { } scaleText && (!float.TryParse(scaleText, out scale) || scale <= 0))
        return OptionError("--scale must be a positive number", "png");
    bool crop = r.Has("crop");

    // One file per page, named as LilyPond names them (ScoreExport.PngPagePaths).
    var options = new ExportOptions { PngScale = scale, CropPng = crop, PaperOverrides = settings, TodoMarks = r.Has("todo") };
    return RunScoreOutputs("png", r, ".png",
        (tree, output) => Report(ScoreExport.Write(tree, "png", output.Path, output.Score, options)));
}

static void ShowPngHelp()
{
    Console.WriteLine("""
        Convert Lily# source to PNG

        Usage: lysc png [options] <input.lys>

        Writes every score of the file: <input>.png for the unnamed score and
        <input>-<name>.png for each other one; a score of several pages writes
        NAME-page1.png, NAME-page2.png, …

        Options:
          -d, --out-dir <folder> Write into this folder (default: the input's folder)
          --score <name>         Write only the named score
          --scale <factor>       Scale factor (default: 2.0 = 192 DPI)
          --crop                 Trim whitespace to the content bounding box
          --todo                 Draw the @todo marks as the preview shows them (red rings, memos)
          --set <KEY=VALUE>      Override a paper or layout value (repeatable): spacingIncrement=1.6,
                                 staffStaffSpacing.basicDistance=9, leftMargin=20mm, raggedRight=false,
                                 systemsPerPage=4, staffSpace=1.5mm, Stem.thickness=1.5 (CLI_REFERENCE)
          -h, --help             Show this help

        Examples:
          lysc png score.lys
          lysc png -d out score.lys
          lysc png --scale 3.0 score.lys    # High DPI (288 DPI)
          lysc png --scale 1.0 score.lys    # Standard DPI (96 DPI)
        """);
}

// ============ MIDI Command ============

static int RunMidi(string[] args)
{
    if (WantsHelp(args))
    {
        ShowMidiHelp();
        return 0;
    }

    var r = PlayOptions(OutputOptions()
        .Value("score", "--score requires a score name", "--score")
        .Flag("tempo-map", "--tempo-map")
        .Flag("reaper-script", "--reaper-script"))
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "midi");
    var play = PlayOf(r);
    if (play.Error != null) return OptionError(play.Error, "midi");
    // --tempo-map: the piece's time for a DAW alone — tempo, meters, keys, section markers, no
    // notes (docs/daw-tempo-map-design.md), as <input>.tempo.mid; --reaper-script: the same as a
    // REAPER script that writes it into the open project, as <input>.reaper.lua.
    string format = r.Has("reaper-script") ? "reaper" : r.Has("tempo-map") ? "tempomap" : "midi";

    return RunScoreOutputs("midi", r, ScoreExport.Extensions[format], (tree, output) =>
    {
        int rc = Report(ScoreExport.Write(tree, format, output.Path, output.Score, play.Options()));
        // A file with no `score` block writes its primary form alone — unless an order was asked.
        if (rc == 0 && output.Score == null && play.Order == null) WarnFormsLeftOut(tree);
        return rc;
    }, play.Reshape);
}

// ============ The order and tempo a caller plays a song in ============
//
// `--order "A B A"` and `--tempo N` (Shosa's request 1, 2026-11-20): `timeline`, `notes`,
// `midi` and `wav` play the song as a program keeping time with it asks — its sections in this
// order instead of the score's form, starting at this tempo. The order is written into the song
// as one more form (SongReading.WithOrder), so every rule of how sections follow is Lily#'s.

static CliParser PlayOptions(CliParser parser) => parser
    .Value("order", "--order requires section names, e.g. --order \"A B A\"", "--order")
    .Value("tempo", "--tempo requires beats a minute, e.g. --tempo 96", "--tempo");

static PlayRequest PlayOf(CliParser.Result r)
{
    var order = r.Get("order")?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    if (order is { Length: 0 })
        return new PlayRequest(null, null, "--order requires section names, e.g. --order \"A B A\"");
    double? tempo = null;
    if (r.Get("tempo") is { } text)
    {
        if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double bpm)
            || !(bpm > 0) || double.IsInfinity(bpm))
            return new PlayRequest(null, null, $"--tempo {text}: give beats a minute, e.g. --tempo 96");
        tempo = bpm;
    }
    return new PlayRequest(order, tempo, null);
}


static void ShowMidiHelp()
{
    Console.WriteLine("""
        Convert Lily# source to MIDI

        Usage: lysc midi [options] <input.lys>

        Writes every score's form: <input>.mid for the unnamed score and
        <input>-<name>.mid for each other one. A .mid holds ONE arrangement, so
        a file of several movements writes one file each — which is what
        LilyPond does too (two \score blocks with \midi { } write ts.mid and
        ts-1.mid).

        Options:
          -d, --out-dir <folder> Write into this folder (default: the input's folder)
          --score <name>         Write only the named score's form
          --order "A B A"        Play these sections in this order instead of the score's form
                                 (names the file has no section of are left out)
          --tempo <bpm>          Start at this tempo; later changes keep their proportions
          --tempo-map            Write the piece's time for a DAW instead, as <input>.tempo.mid:
                                 the tempo (rit. and fermatas in), the meters (a pickup or a short
                                 bar as a bar of its own length), the keys and a marker at each
                                 section — no notes
          --reaper-script        The same tempo map as a REAPER script, <input>.reaper.lua: run it in
                                 REAPER (Actions > ReaScript > Run) to write it into the open project
          -h, --help             Show this help

        Examples:
          lysc midi score.lys
          lysc midi --tempo-map score.lys      # score.tempo.mid, to import into a DAW
          lysc midi --reaper-script score.lys  # score.reaper.lua, to run in REAPER
          lysc midi -d out score.lys
          lysc midi --score movement2 multi-movement.lys
        """);
}

// ============ WAV Command ============

static int RunWav(string[] args)
{
    if (WantsHelp(args))
    {
        ShowWavHelp();
        return 0;
    }

    var r = PlayOptions(OutputOptions()
        .Value("score", "--score requires a score name", "--score")
        .Value("soundfont", "--soundfont requires a SoundFont 2 file (.sf2)", "--soundfont")
        .Value("singer", "--singer requires a cantoria program", "--singer")
        .Value("voice", "--voice requires a voice name (engine/name)", "--voice")
        .Value("mix", "--mix requires a mix's name", "--mix")
        .Value("node", "--node requires the Node.js executable", "--node"))
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "wav");
    var play = PlayOf(r);
    if (play.Error != null) return OptionError(play.Error, "wav");

    // No font is bundled (owner's decision 2026-10-12): the user names one, here or once in
    // the environment.
    string? font = r.Get("soundfont") ?? Environment.GetEnvironmentVariable("LILYSHARP_SOUNDFONT");
    if (string.IsNullOrWhiteSpace(font))
        return OptionError("name a sound font with --soundfont <file>, or set LILYSHARP_SOUNDFONT", "wav");

    // The editor's renderer, where its script stands beside lysc and a Node.js is found: the
    // preview's sound, with the file's mix (owner's decision 2026-11-28, docs/mix-engine-design.md
    // §4.7). Without either, the built-in synth — said once, and the file is still written.
    string? script = LilySharp.Core.Audio.NodeRender.ScriptAt(AppContext.BaseDirectory);
    string? node = LilySharp.Core.Audio.NodeRender.NodeAt(r.Get("node"), out string? missingNode);
    if (missingNode != null)
        return OptionError($"Node.js not found: {missingNode}", "wav");
    var renderer = script != null && node != null ? new LilySharp.Core.Audio.NodeRender(node, script) : null;
    if (renderer == null)
    {
        string why = script == null
            ? $"{LilySharp.Core.Audio.NodeRender.ScriptName} is not beside lysc"
            : "Node.js was not found (install Node.js 18 or later, or name one with --node or LILYSHARP_NODE)";
        if (r.Get("mix") != null)
            return OptionError($"--mix needs the editor's renderer: {why}", "wav");
        if (LilySharp.Core.Audio.WavRenderer.SoundFontProblem(font) is { } problem)
            return OptionError(LilySharp.Core.Audio.NodeRender.SoundFontProblem(font) == null
                ? $"{problem}; the editor's renderer reads it, but {why}" : problem, "wav");
        Console.Error.WriteLine($"lysc wav: {why}; playing through the built-in synth (a simpler sound, and the score's mix is not applied)");
    }
    else if (LilySharp.Core.Audio.NodeRender.SoundFontProblem(font) is { } problem)
        return OptionError(problem, "wav");

    // Nor is a singing engine (docs/singing-design.md §6): a `cantoria` program the user
    // names, here or once in the environment, sings the parts the score sings.
    string? singer = r.Get("singer") ?? Environment.GetEnvironmentVariable("LILYSHARP_SINGER");
    if (string.IsNullOrWhiteSpace(singer))
        singer = null;
    if (singer != null && LilySharp.Core.Audio.CantoriaProgram.Problem(singer) is { } singerProblem)
        return OptionError(singerProblem, "wav");
    if (singer == null && r.Get("voice") != null)
        return OptionError("--voice names the singer's voice: name the singer too, with --singer <program> or LILYSHARP_SINGER", "wav");

    var engine = singer != null ? new LilySharp.Core.Audio.CantoriaProgram(singer, r.Get("voice")) : null;
    return RunScoreOutputs("wav", r, ".wav", (tree, output) =>
    {
        var options = new ExportOptions
        {
            SoundFont = font, Singer = engine, PlayForm = play.Form, Tempo = play.Tempo,
            Renderer = renderer, MixName = r.Get("mix"),
        };
        int rc = Report(ScoreExport.Write(tree, "wav", output.Path, output.Score, options));
        if (rc == 0 && output.Score == null && play.Order == null) WarnFormsLeftOut(tree);
        return rc;
    }, play.Reshape);
}

static void ShowWavHelp()
{
    Console.WriteLine("""
        Render Lily# source to sound (WAV)

        Usage: lysc wav --soundfont <file> [options] <input.lys>

        Plays each score through a sound font and writes the sound: <input>.wav for the
        unnamed score and <input>-<name>.wav for each other one (16-bit stereo, 44.1 kHz,
        the last notes left to ring out).

        The sound is the editor's: the notes the preview plays, through the preview's synth,
        with the file's `mix` — each line's volume and place — as the editor's Export writes
        it. That renderer runs under Node.js (18 or later): `node` on the PATH, or the one
        --node or the LILYSHARP_NODE environment variable names (VS Code's own executable
        serves). Without a Node.js, the file is played through a built-in synth instead — a
        simpler sound, a SoundFont 2 (.sf2) only, and no mix — and lysc says so.

        No sound font comes with Lily#: name one — GeneralUser GS is one — with --soundfont,
        or once in the LILYSHARP_SOUNDFONT environment variable: a SoundFont 2 (.sf2), a
        compressed .sf3, or a DLS bank (Windows' gm.dls).

        With --singer, the parts the score sings — a staff with its words under it — are
        sung by a cantoria program (https://github.com/yotsuda/cantoria; it drives the
        voices installed on this machine: DiffSinger, Sinsy, UTAU, VOICEVOX) and the voice is mixed
        into the file in the instrument's place, as the preview's Export does. A part the
        score also plays on a staff without words sounds both ways. A voice that cannot
        be sung (no engine set up) leaves the instrument, with a warning; a Japanese
        voice rests on a syllable that is not kana (Ah, la, yeah... are sung as kana). The program is first asked who would sing each `singer` line on
        this machine: a line no installed voice can sing (Latin words, where no voice
        sings Latin) is a warning and its part's instrument plays; a line that says a
        gender alone is sung by that gender's voice. `lysc check --singer` asks the same
        without rendering.

        Options:
          --soundfont <file>     The sound font to play through (default: LILYSHARP_SOUNDFONT)
          --mix <name>           Hear this named mix instead of the score's own
          --node <file>          The Node.js to render with (default: LILYSHARP_NODE, then the PATH's node)
          --singer <program>     The cantoria program that sings the lyrics (default: LILYSHARP_SINGER)
          --voice <engine/name>  Its voice, e.g. diffsinger/Qixuan or diffsinger/TIGER (default: the program's)
          -d, --out-dir <folder> Write into this folder (default: the input's folder)
          --score <name>         Write only the named score's form
          --order "A B A"        Play these sections in this order instead of the score's form
          --tempo <bpm>          Start at this tempo; later changes keep their proportions
          -h, --help             Show this help

        Examples:
          lysc wav --soundfont GeneralUser.sf2 score.lys
          lysc wav --soundfont GeneralUser.sf2 -d out --score movement2 suite.lys
          lysc wav --soundfont GeneralUser.sf2 --singer cantoria --voice diffsinger/Qixuan song.lys
        """);
}

// ============ VSQX Command ============

static int RunVsqx(string[] args)
{
    if (WantsHelp(args))
    {
        Console.WriteLine("""
            Convert Lily# source to a VOCALOID4 sequence (.vsqx)

            The first part carrying lyrics becomes the vocal track (Piapro
            Studio / VOCALOID4+ import this directly). Kana lyrics get
            VOCALOID phonemes; ties merge; rests become gaps.

            Usage: lysc vsqx [options] <input.lys>

            Writes <input>.vsqx.

            Options:
              -d, --out-dir <folder> Write into this folder (default: the input's folder)
              -h, --help             Show this help
            """);
        return 0;
    }

    var r = OutputOptions().Parse(args);
    if (r.Error != null) return OptionError(r.Error, "vsqx");
    var (inputPath, dir, error) = ResolveOutputs(r);
    if (error != null) return OptionError(error, "vsqx");
    string outputPath = OutputPathFor(inputPath!, dir!, ".vsqx");

    return RunOutputCommand(inputPath!, null,
        tree => Report(ScoreExport.Write(tree, "vsqx", outputPath, null)));
}

// ============ MusicXML Command ============

static int RunXml(string[] args)
{
    if (WantsHelp(args))
    {
        ShowXmlHelp();
        return 0;
    }

    return RunFormOutput(args, "xml", ".xml",
        (tree, output) => Report(ScoreExport.Write(tree, "musicxml", output.Path, output.Score)));
}

static void ShowXmlHelp()
{
    Console.WriteLine("""
        Convert Lily# source to MusicXML

        Usage: lysc xml [options] <input.lys>

        Writes every score's form: <input>.xml for the unnamed score and
        <input>-<name>.xml for each other one. One document holds ONE
        arrangement, so a file of several movements writes one file each.

        Options:
          -d, --out-dir <folder> Write into this folder (default: the input's folder)
          --score <name>         Write only the named score's form
          -h, --help             Show this help

        Examples:
          lysc xml score.lys
          lysc xml -d out score.lys
          lysc xml --score movement2 multi-movement.lys
        """);
}

// ============ LilyPond Command ============

static int RunLy(string[] args)
{
    if (WantsHelp(args))
    {
        ShowLyHelp();
        return 0;
    }

    // `--pin-fonts` belongs to the twin alone, not to the one-form-per-file shape the
    // three exporters share, so it is taken here before RunFormOutput's strict parser —
    // the same reason --verbose and --batch are stripped before the per-command parsers.
    bool pinFonts = args.Contains("--pin-fonts");
    var rest = pinFonts ? args.Where(a => a != "--pin-fonts").ToArray() : args;
    var options = new ExportOptions { PinFonts = pinFonts };
    return RunFormOutput(rest, "ly", ".ly",
        (tree, output) => Report(ScoreExport.Write(tree, "ly", output.Path, output.Score, options)));
}

// ============ LRC Command ============

static int RunLrc(string[] args)
{
    if (WantsHelp(args))
    {
        Console.WriteLine("""
            Write a score's words as a timed lyrics file (.lrc)

            Usage: lysc lrc [options] <input.lys>

            Writes every score: <input>.lrc for the unnamed score and <input>-<name>.lrc
            for each other one. A line of the file is a line of the lyrics block as
            written — at most about four bars, and a section begins a line — stamped
            with the second its first syllable is sung at the score's tempo. The words
            as printed, in the order the form sings them; Japanese and Chinese without
            spaces but where the voice rests.

            Options:
              -d, --out-dir <folder> Write into this folder (default: the input's folder)
              --score <name>         Write only the named score
              --words <name>         The part's words to write (PART, or PART/TRACK where
                                     the part sings several); default: the first sung
              --syllables            Stamp each syllable too (enhanced LRC, which karaoke
                                     players light word by word)
              -h, --help             Show this help

            A chart with a recording beside it is timed by the score here; the editor's
            Export writes it on the recording's seconds.
            """);
        return 0;
    }
    // (taken before RunFormOutput's strict parser, as `lysc ly --pin-fonts` is)
    var rest = new List<string>();
    string? words = null;
    bool syllables = false;
    for (int i = 0; i < args.Length; i++)
    {
        if (args[i] == "--syllables") syllables = true;
        else if (args[i] == "--words")
        {
            if (i + 1 >= args.Length) return OptionError("--words needs a name", "lrc");
            words = args[++i];
        }
        else rest.Add(args[i]);
    }
    var options = new ExportOptions { LrcWords = words, LrcEachSyllable = syllables };
    return RunFormOutput(rest.ToArray(), "lrc", ".lrc",
        (tree, output) => Report(ScoreExport.Write(tree, "lrc", output.Path, output.Score, options)));
}

static void ShowLyHelp()
{
    Console.WriteLine("""
        Convert Lily# source to LilyPond (.ly)

        Usage: lysc ly [options] <input.lys>

        Writes every score: <input>.ly for the unnamed score and <input>-<name>.ly
        for each other one.

        Options:
          -d, --out-dir <folder> Write into this folder (default: the input's folder)
          --score <name>         Write only the named score
          --pin-fonts            Write a \paper block that pins the text faces
                                 (property-defaults.fonts.serif / .sans) so that
                                 a `lilypond -dbackend=svg` run of the twin uses
                                 the same faces as its pdf/png would
          -h, --help             Show this help

        The octave marks you wrote in the .lys are preserved verbatim: an
        `octave absolute` source is wrapped in \fixed c', a relative one in
        \relative c', so the pitches stay identical in real LilyPond.

        The twin writes no \paper block by default. LilyPond 2.26 replaces the
        serif and sans faces with generic names under its svg backend only, and
        fontconfig then picks a machine-dependent font, so text widths measured
        from a twin's svg drift from its pdf. --pin-fonts writes the two lines the
        LP-fidelity probes carry for that reason; use it when you measure a twin
        through svg, not when you print it.

        The twin writes one \score, so a file of several movements writes one .ly
        each.

        Examples:
          lysc ly score.lys
          lysc ly -d out score.lys
          lysc ly --score movement2 multi-movement.lys
        """);
}

// ============ Import Command ============

static int RunImport(string[] args)
{
    if (WantsHelp(args))
    {
        Console.WriteLine("""
            Import MusicXML, a MIDI file or ABC notation into a Lily# source file

            Usage: lysc import [options] <input.(xml|musicxml|mxl|mid|abc)>

            Reads a MusicXML score (or an .mxl zip) and writes an idiomatic Lily#
            source file, <input>.lys, that renders the same music. Import is an
            opinionated, non-unique mapping: the result is a faithful STARTING POINT
            to edit, not a byte round-trip. Anything not representable is reported,
            never emitted wrong.

            A Standard MIDI File (.mid) is read too. It is a performance, not a page:
            its notes are brought to sixteenths and triplet eighths, a part is read as
            two voices at most, and spelling, key (where none is stated) and clefs are
            Lily#'s reading. Its tracks' names, sounds, words and tempos are kept.

            ABC notation (.abc, ABC 2.1) is read too, with its repeats and endings,
            chord names, words (w:) and voices (V:). A file of several tunes (X:) gives
            a .lys per tune, in a folder named after the file: tunes/001-title.lys.
            What it leaves out (P:, W:, macros, voice overlays) goes to the report.

            Options:
              -d, --out-dir <folder> Write into this folder (default: the input's folder)
              -r, --relative         Emit relative-octave notes (default: absolute)
              -h, --help             Show this help

            Examples:
              lysc import song.xml
              lysc import -d books song.mxl
              lysc import --relative song.xml
              lysc import song.mid
              lysc import tune.abc
              lysc import reels.abc                 # several tunes: reels/001-....lys, ...
            """);
        return 0;
    }

    var r = OutputOptions()
        .Flag("relative", "-r", "--relative")
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "import");

    var (inputPath, dir, ioError) = ResolveOutputs(r);
    if (ioError != null) return OptionError(ioError, "import");

    try
    {
        var bytes = File.ReadAllBytes(inputPath!);
        var pieces = new LilySharp.Core.MusicXmlImport.MusicXmlImporter().ImportPieces(bytes, r.Has("relative"));
        static void Report(LilySharp.Core.MusicXmlImport.ImportReport report, string indent)
        {
            if (!report.HasWarnings)
                return;
            Console.WriteLine($"{indent}Imported with {report.Warnings.Count} approximation(s):");
            foreach (var w in report.Warnings)
                Console.WriteLine($"{indent}  - {w}");
        }
        if (pieces.Count == 1)
        {
            string outputPath = OutputPathFor(inputPath!, dir!, ".lys");
            File.WriteAllText(outputPath, pieces[0].Lys);
            Console.WriteLine($"Created: {outputPath}");
            Report(pieces[0].Report, "  ");
            return 0;
        }

        // An ABC tune book: a .lys per tune, in a folder named after the book (owner's decision
        // 2026-11-18, docs/abc-import-design.md §3).
        string folder = Path.Combine(dir!, Path.GetFileNameWithoutExtension(inputPath!));
        Directory.CreateDirectory(folder);
        int written = 0;
        foreach (var piece in pieces)
        {
            if (piece.Lys == null)
            {
                Console.Error.WriteLine($"  Not read: {piece.Name}: {piece.Error}");
                continue;
            }
            string outputPath = Path.Combine(folder, piece.Name + ".lys");
            File.WriteAllText(outputPath, piece.Lys);
            written++;
            Console.WriteLine($"Created: {outputPath}");
            Report(piece.Report, "  ");
        }
        Console.WriteLine($"{written} of {pieces.Count} tunes written to {folder}");
        return written == pieces.Count ? 0 : 1;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(CliParser.Verbose ? ex.ToString() : $"Error: {ex.Message}");
        return 1;
    }
}

// ============ Octave Command ============

static int RunOctave(string[] args)
{
    if (WantsHelp(args))
    {
        Console.WriteLine("""
            Usage: lysc octave (--absolute | --relative) [options] <input.lys>

            Rewrites a Lily# source file into the other octave mode, keeping every
            note at the pitch it sounds now: the `octave absolute` / `octave relative`
            directives are replaced, and each note's ' and , marks are recomputed.
            Nothing else in the file changes. The result is compiled and compared
            note by note before it is written; a file that cannot be converted
            exactly is left alone and the reason is printed.

            Without -i or -d the result goes to standard output.

            Options:
              -a, --absolute         Convert to `octave absolute` (bare c = C3, as in LilyPond)
              -r, --relative         Convert to relative octaves (the default mode)
              -i, --in-place         Overwrite the input
              -d, --out-dir <folder> Write <input>.lys into this folder
              -h, --help             Show this help

            Examples:
              lysc octave --absolute song.lys             # print the absolute version
              lysc octave --relative -i song.lys          # convert in place
              lysc octave --absolute -d absolute song.lys # absolute/song.lys
            """);
        return 0;
    }

    var r = OutputOptions()
        .Flag("absolute", "-a", "--absolute")
        .Flag("relative", "-r", "--relative")
        .Flag("in-place", "-i", "--in-place")
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "octave");
    if (r.Has("absolute") == r.Has("relative"))
        return OptionError("give exactly one of --absolute or --relative", "octave");
    if (r.Has("in-place") && r.Get("out-dir") != null)
        return OptionError("--in-place and --out-dir are mutually exclusive.", "octave");
    var (inputPath, dir, ioError) = ResolveOutputs(r);
    if (ioError != null) return OptionError(ioError, "octave");
    string? outputPath = r.Has("in-place") ? inputPath
        : r.Get("out-dir") != null ? OutputPathFor(inputPath!, dir!, ".lys")
        : null;

    try
    {
        var source = File.ReadAllText(inputPath!);
        var target = r.Has("absolute")
            ? LilySharp.Core.Editing.OctaveMode.Absolute
            : LilySharp.Core.Editing.OctaveMode.Relative;
        var result = LilySharp.Core.Editing.OctaveModeConverter.Convert(source, target);
        if (result.NewText == null)
        {
            Console.Error.WriteLine($"Error: {result.Error}");
            return 1;
        }
        if (outputPath == null)
        {
            Console.Write(result.NewText);
            return 0;
        }
        File.WriteAllText(outputPath, result.NewText);
        Console.WriteLine($"Created: {outputPath} ({result.ChangedPitches} note(s) re-marked)");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(CliParser.Verbose ? ex.ToString() : $"Error: {ex.Message}");
        return 1;
    }
}

// ============ Harmonize Command ============

static int RunHarmonize(string[] args)
{
    if (WantsHelp(args))
    {
        Console.WriteLine("""
            Usage: lysc harmonize <input.lys>

            Reads the melody and key and prints a `chords harmony { … }` part — one
            diatonic chord per measure — a starting point to drop into your section
            (referenced with `staff <melody> with chords harmony`) and edit.
            """);
        return 0;
    }

    var r = new CliParser(maxPositionals: 1).Parse(args);
    if (r.Error != null) return OptionError(r.Error, "harmonize");
    if (r.Positionals.Count == 0)
    {
        Console.Error.WriteLine("Error: no input file. Try: lysc harmonize score.lys");
        return 1;
    }

    return RunOutputCommand(r.Positionals[0], null, tree =>
    {
        var block = LilySharp.Core.Harmony.ChordHarmonizer.Harmonize(tree);
        if (block == null)
        {
            Console.Error.WriteLine("No melody found to harmonize.");
            return 1;
        }
        Console.WriteLine(block);
        return 0;
    });
}

// ============ Shape Command ============

// `lysc shape D Am7 D/F#` (Orecchiante's request 9, owner's request 2026-11-16): the chord diagram the
// editor writes first on a chord with none — Ctrl+Shift+Up / Down's first shape, ChordShapes.Default
// (LilyPond's predefined one, else the first of Lily#'s order) — so a chart written elsewhere can
// carry it without a second table of shapes. One line a name: the name, a tab, the shape (empty
// when the name is not a chord the rows read, or no shape plays it). Exit 0 whatever the names; 1
// for no name or an unknown tuning.
static int RunShape(string[] args)
{
    if (WantsHelp(args))
    {
        Console.WriteLine("""
            Usage: lysc shape <chord>... [--tuning <name>]

            Prints the default chord diagram of each chord name — the shape the editor's
            Ctrl+Shift+Up / Down writes first on a chord with none — one line a name:
            the name, a tab, the shape (xx0232; a fret past 9 written -10-). The shape is
            empty when the name is not a chord a chords row reads, or nothing plays it.
            Names are read as a chords row reads them (D, Am7, F#m7b5, D/F#).

            Options:
              --tuning <name>   The instrument's strings (default: guitar), e.g. ukulele,
                                guitarDropD — any tuning a chordTuning line takes.

            Exit code: 0 (an unreadable name prints an empty shape); 1 for no name or
            an unknown tuning.
            """);
        return 0;
    }
    string tuningWord = "guitar";
    var names = new List<string>();
    for (int i = 0; i < args.Length; i++)
    {
        if (args[i] == "--tuning")
        {
            if (i + 1 >= args.Length)
            {
                Console.Error.WriteLine("Error: --tuning needs a name, e.g. --tuning ukulele");
                return 1;
            }
            tuningWord = args[++i];
        }
        else if (args[i].StartsWith("--", StringComparison.Ordinal))
            return OptionError($"unknown option '{args[i]}'", "shape");
        else
            names.Add(args[i]);
    }
    if (names.Count == 0)
    {
        Console.Error.WriteLine("Error: no chord name. Try: lysc shape D Am7");
        return 1;
    }
    if (!LilySharp.Core.Tablature.Tunings.Names.Contains(tuningWord))
    {
        Console.Error.WriteLine($"Error: unknown tuning '{tuningWord}'. Known: {string.Join(", ", LilySharp.Core.Tablature.Tunings.Names.OrderBy(n => n, StringComparer.Ordinal))}");
        return 1;
    }
    var tuning = LilySharp.Core.Tablature.Tunings.Parse(tuningWord);
    var output = new System.Text.StringBuilder();
    foreach (string name in names)
    {
        string shape = LilySharp.Core.Music.ChordStructure.TryParseChordEntry(name, out var chord)
                       && LilySharp.Core.Music.ChordShapes.Default(tuning, chord) is { } chosen
            ? LilySharp.Core.Music.ChordVoicings.Spell(chosen.Frets)
            : "";
        output.Append(name).Append('\t').Append(shape).Append('\n');
    }
    Console.Out.Write(output.ToString());
    return 0;
}

// ============ Timeline and Notes Commands ============

// `lysc timeline` / `lysc notes` (Shosa's request 1, 2026-11-20): a song as a program keeping
// time with it needs it — Shosa dances to it. The JSON is an agreement (SongReading.Protocol,
// given by `lysc --version --json`; SongReadingShapeTests keep its shape). Always JSON and exit 0
// for a song that cannot be read too: its `error` is for the person who wrote the dance. Exit 1 is
// for a command line that is wrong (no file named, a bad --tempo).
static int RunSong(string command, string[] args)
{
    if (WantsHelp(args))
    {
        Console.WriteLine($$"""
            Usage: lysc {{command}} <input.lys> [--score <name>] [--order "A B A"] [--tempo <bpm>]

            {{(command == "timeline"
                ? """
                  Prints the song as it is played, as JSON: {error, tempo, beatsPerBar, beatUnit,
                  sections, plays, scores, tempos, meters, sung, strums}. A beat is the lower number of
                  the time in force; plays are {name, beats, pickup} in the order they are played
                  (pickup: the beats before the section's first bar line). The piece ends at its last
                  bar line. sung is what Lily# sings, a voice each: {part, singer, syllables}, each
                  syllable [beat, beats, text] as the voice sings it (a melisma lasts to its last note).
                  strums is what a hand strums, a part each: {part, row, tuning, capo, strokes}, each
                  stroke [beat, beats, shape, way] (shape as lysc shape writes it, from the capo;
                  way "down" for @downBow, "up" for @upBow, else null).
                  """
                : """
                  Prints every note as it is played, as JSON: {error, notes}, each note
                  [beat, beats, pitch, velocity, timbre, program, channel] in the order they start
                  (at once: by pitch). Beats are the timeline's; pitch is a MIDI number (.5 is a
                  quarter tone); timbre is the preview's family (0 piano … 8 voice, 9 drums);
                  program is the General MIDI instrument (-1 when the part names none).
                  """)}}
            A song that cannot be read prints its reason as "error", with exit code 0.
            `lysc --version --json` gives the version of this shape ("protocol").

            Options:
              --score <name>     One of the song's scores (its default without)
              --order "A B A"    Play these sections in this order instead of the score's form
                                 (names the file has no section of are left out)
              --tempo <bpm>      Start at this tempo; later changes keep their proportions
            """);
        return 0;
    }

    var r = PlayOptions(new CliParser(maxPositionals: 1)
        .Value("score", "--score requires a score name", "--score"))
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, command);
    if (r.Positionals.Count == 0) return OptionError("Input file required", command);
    var play = PlayOf(r);
    if (play.Error != null) return OptionError(play.Error, command);

    var song = SongReading.FromFile(r.Positionals[0], r.Get("score"), play.Order, play.Tempo);
    var camel = new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase };
    // The serializer escapes every non-ASCII letter (\uXXXX), so the console's code page cannot garble a name.
    Console.WriteLine(command == "timeline"
        ? System.Text.Json.JsonSerializer.Serialize(song.Timeline, camel)
        : System.Text.Json.JsonSerializer.Serialize(new { error = song.Timeline.Error, notes = song.Notes() }));
    return 0;
}

// ============ Link Command ============

// `lysc link` (Suonatore's request 20, 2026-12-28): the song the editor's exports give a companion
// (`song(uri, { score })`, Playback.LinkSong), for a program that plays it without the editor —
// `suonatore render` sounds a section through its VST host for Cattedra. The JSON is LinkSong's own
// shape (its property names as they are, PascalCase), with LinkVersion before it. Always JSON and
// exit 0 for a song that cannot be read too (its Error says why), as `lysc notes`; exit 1 is for a
// command line that is wrong.
static int RunLink(string[] args)
{
    if (WantsHelp(args))
    {
        Console.WriteLine("""
            Usage: lysc link <input.lys> [--score <name>] [--order "A B A"] [--tempo <bpm>]

            Prints the song a DAW or Suonatore plays, as JSON: the editor's link song
            (docs/daw-link-design.md §4) — {LinkVersion, Parts, Tempo, Meters, Markers, End,
            TempoKey, Mix, Error}. Every part of the file with its notes in quarter notes from
            the start (repeats played out), its channel, program, `sound` and expression map;
            the tempo map the DAW is made to run by; the score's mix.
            A song that cannot be read prints its reason as "Error", with exit code 0.
            LinkVersion is the version of this shape (also `lysc --version --json`).

            Options:
              --score <name>     One of the song's scores (its default without)
              --order "A B A"    Play these sections in this order instead of the score's form
                                 (names the file has no section of are left out)
              --tempo <bpm>      Start at this tempo; later changes keep their proportions
            """);
        return 0;
    }

    var r = PlayOptions(new CliParser(maxPositionals: 1)
        .Value("score", "--score requires a score name", "--score"))
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "link");
    if (r.Positionals.Count == 0) return OptionError("Input file required", "link");
    var play = PlayOf(r);
    if (play.Error != null) return OptionError(play.Error, "link");

    var song = LilySharp.Core.Playback.LinkSong.FromFile(r.Positionals[0], r.Get("score"), play.Order, play.Tempo);
    var json = System.Text.Json.JsonSerializer.SerializeToNode(song)!.AsObject();
    var output = new System.Text.Json.Nodes.JsonObject { ["LinkVersion"] = LilySharp.Core.Playback.LinkSong.Version };
    foreach (var (key, value) in json.ToList())
    {
        json.Remove(key);
        output[key] = value;
    }
    // The serializer escapes every non-ASCII letter (\uXXXX), so the console's code page cannot garble a name.
    Console.WriteLine(output.ToJsonString());
    return 0;
}

// ============ Review Command ============

static int RunReview(string[] args)
{
    if (WantsHelp(args))
    {
        ShowReviewHelp();
        return 0;
    }

    var r = new CliParser(maxPositionals: 1)
        .Flag("json", "--json")
        .Value("focus", "--focus requires key, rhythm, form, parts or notation", "--focus")
        .Value("audience", "--audience requires beginner, intermediate or advanced", "--audience")
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "review");
    if (r.Get("focus") is { } focus && focus is not ("key" or "rhythm" or "form" or "parts" or "notation"))
        return OptionError($"--focus {focus}: give key, rhythm, form, parts or notation", "review");
    if (r.Get("audience") is { } audience && audience is not ("beginner" or "intermediate" or "advanced"))
        return OptionError($"--audience {audience}: give beginner, intermediate or advanced", "review");
    if (r.Positionals.Count == 0)
        return OptionError("Input file required", "review");

    var inputPath = r.Positionals[0];
    if (!File.Exists(inputPath))
    {
        Console.Error.WriteLine($"Error: File not found: {inputPath}");
        return 1;
    }

    try
    {
        string source = File.ReadAllText(inputPath);
        string report = LilySharp.Core.Editing.ScoreReview.Json(source, r.Get("audience") ?? "beginner", r.Get("focus"));
        Console.Write(r.Has("json") ? report + Environment.NewLine : LilySharp.Core.Editing.ScoreReview.Text(source, r.Get("focus")));
        // What it finds is advice: a piece may mean any of it. Only a score that cannot be read fails.
        return System.Text.Json.Nodes.JsonNode.Parse(report)!["compiles"]!.GetValue<bool>() ? 0 : 1;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(CliParser.Verbose ? ex.ToString() : $"Error: {ex.Message}");
        return 1;
    }
}

static void ShowReviewHelp()
{
    Console.WriteLine("""
        Review a piece as music: what it is, what works, and what to look at.
        The points are counts, not judgements: the style of the piece decides.

        Usage: lysc review <input.lys>

        Arguments:
          <input.lys>        Input Lily# source file

        Options:
          --json             Print the report as JSON
          --focus <theme>    The points of one theme alone:
                             key, rhythm, form, parts or notation
          --audience <who>   Given back in the JSON, for an AI that explains it:
                             beginner, intermediate or advanced
          -h, --help         Show this help

        Examples:
          lysc review score.lys
          lysc review score.lys --focus key
          lysc review score.lys --json
        """);
}

// ============ Check Command ============

static int RunCheck(string[] args)
{
    if (WantsHelp(args))
    {
        ShowCheckHelp();
        return 0;
    }

    var r = new CliParser(maxPositionals: 1)
        .Flag("pitches", "-p", "--pitches")
        .Flag("todo-as-error", "--todo-as-error")
        .Flag("no-todo", "--no-todo")
        .Value("singer", "--singer requires a cantoria program", "--singer")
        .Value("voice", "--voice requires a voice name (engine/name)", "--voice")
        .Value("score", "--score requires a score name", "--score")
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "check");
    if (r.Has("todo-as-error") && r.Has("no-todo"))
        return OptionError("--todo-as-error and --no-todo cannot be used together", "check");

    // Who would sing the file HERE is asked only where the user names the singer (owner's
    // decision 2026-11-13: the compiler knows nothing of what is installed, so a plain `check`
    // says the same on every machine): --singer, or LILYSHARP_SINGER, as `lysc wav` reads it.
    string? singer = r.Get("singer") ?? Environment.GetEnvironmentVariable("LILYSHARP_SINGER");
    if (string.IsNullOrWhiteSpace(singer))
        singer = null;
    if (singer == null && r.Get("voice") != null)
        return OptionError("--voice names the singer's voice: name the singer too, with --singer <program> or LILYSHARP_SINGER", "check");
    if (singer == null && r.Get("score") != null)
        return OptionError("--score picks the score whose singers are asked after: name the singer too, with --singer <program> or LILYSHARP_SINGER", "check");

    if (r.Positionals.Count == 0)
        return OptionError("Input file required", "check");

    var inputPath = r.Positionals[0];
    if (!File.Exists(inputPath))
    {
        Console.Error.WriteLine($"Error: File not found: {inputPath}");
        return 1;
    }

    return ExecuteCheck(inputPath, r.Has("pitches"),
        r.Has("todo-as-error") ? TodoReport.AsError : r.Has("no-todo") ? TodoReport.Silent : TodoReport.AsInfo,
        singer != null ? new LilySharp.Core.Audio.CantoriaProgram(singer, r.Get("voice")) : null, r.Get("score"));
}

static void ShowCheckHelp()
{
    Console.WriteLine("""
        Check Lily# source syntax

        Usage: lysc check [options] <input.lys>

        Arguments:
          <input.lys>      Input Lily# source file

        With --singer, it also asks a cantoria program (https://github.com/yotsuda/cantoria)
        who would sing each `singer` line on THIS machine, without singing: a line no
        installed voice can sing (Latin words, where no voice sings Latin) is a warning at
        that line - its part's instrument plays instead - and the lines that have a singer
        are listed with their voice. The exit code is the check's own. Without --singer
        (and LILYSHARP_SINGER), the check says the same on every machine.

        Options:
          -p, --pitches    Also print each note's resolved absolute pitch
                           (written -> resolved), so relative-octave mistakes
                           are visible before rendering
          --todo-as-error  Report each @todo mark as an error (exit code 1
                           while any is left)
          --no-todo        Do not report @todo marks
          --singer <program>     The cantoria program asked who would sing (default: LILYSHARP_SINGER)
          --voice <engine/name>  The voice of the lines that name none, as `lysc wav --voice`
          --score <name>         Ask after the named score's singers only
          -h, --help       Show this help

        Examples:
          lysc check score.lys
          lysc check score.lys --pitches
          lysc check score.lys --todo-as-error
          lysc check --singer cantoria song.lys
        """);
}

static int ExecuteCheck(string inputPath, bool showPitches = false, TodoReport todos = TodoReport.AsInfo,
    LilySharp.Core.Audio.SingingEngine? singer = null, string? scoreName = null)
{
    try
    {
        var (source, tree, usingDiagnostics) = LoadAndParse(inputPath);
        var allDiagnostics = CollectDiagnostics(tree, usingDiagnostics, pageChecks: true);
        // The @todo marks themselves (LYS4026), not a malformed or repeated one.
        if (todos == TodoReport.Silent)
            allDiagnostics = allDiagnostics.Where(d => d.Code != DiagnosticCodes.TodoMark).ToList();
        bool IsError(Diagnostic d) => d.Severity == DiagnosticSeverity.Error
                                      || (todos == TodoReport.AsError && d.Code == DiagnosticCodes.TodoMark);

        if (showPitches)
            PrintResolvedPitches(source, tree);

        if (allDiagnostics.Count == 0)
        {
            if (!showPitches)
                Console.WriteLine("No errors found.");
            if (singer != null)
                ReportSingers(inputPath, source, tree, singer, scoreName, fileHasErrors: false);
            return 0;
        }

        bool hasErrors = false;
        foreach (var diag in allDiagnostics)
        {
            var severity = IsError(diag) ? "error" : diag.Severity switch
            {
                DiagnosticSeverity.Warning => "warning",
                _ => "info"
            };
            if (IsError(diag)) hasErrors = true;
            Console.WriteLine($"{inputPath}({LineCol(source, diag.Span.Start)}): {severity}: {diag.Message}");
            // The places the diagnostic is about besides its own (Diagnostic.Related), as
            // `note:` lines under it — indented, and never counted as a warning of their own.
            foreach (var related in diag.Related)
                Console.WriteLine($"  {inputPath}({LineCol(source, related.Span.Start)}): note: {related.Message}");
        }

        if (singer != null)
            ReportSingers(inputPath, source, tree, singer, scoreName, hasErrors);
        return hasErrors ? 1 : 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(CliParser.Verbose ? ex.ToString() : $"Error: {ex.Message}");
        return 1;
    }
}

/// <summary>
/// <c>lysc check --singer</c>: who would sing the file's <c>singer</c> lines on this machine
/// (owner's decisions 2026-11-13; <see cref="LilySharp.Core.Audio.SingerPlan"/>). One question
/// to the cantoria program for every score's sung voices (or <c>--score</c>'s); a line with no
/// singer is a warning AT THE LINE, in the shape of the compiler's own, and the lines that have
/// one are listed with their voice. Nothing here changes the check's exit code: a line nobody
/// can sing plays on its part's instrument, and the file is as right as it was. Whatever goes
/// wrong with the asking is one line.
/// </summary>
static void ReportSingers(string inputPath, string source, SyntaxTree tree,
    LilySharp.Core.Audio.SingingEngine singer, string? scoreName, bool fileHasErrors)
{
    if (fileHasErrors || tree.HasErrors)
    {
        Console.WriteLine("Singers: not asked (fix the errors above first).");
        return;
    }
    try
    {
        var scores = scoreName == null
            ? LilySharp.Core.Svg.Collector.RenderSpecParser.FindAllDeclared(tree).ToList()
            : LilySharp.Core.Svg.Collector.RenderSpecParser.FindDeclaredByName(tree, scoreName) is { } one ? [one] : [];
        if (scoreName != null && scores.Count == 0)
        {
            Console.WriteLine($"Singers: not asked (the file has no score '{scoreName}').");
            return;
        }
        string? voice = (singer as LilySharp.Core.Audio.CantoriaProgram)?.Voice;
        var asked = scores.SelectMany(s => LilySharp.Core.Audio.SingerPlan.AskedOfScore(tree, s.Spec, voice)).ToList();
        if (asked.Count == 0)
        {
            Console.WriteLine("Singers: none (no score of this file sings a singer line).");
            return;
        }
        var (plan, problem) = LilySharp.Core.Audio.SingerPlan.Ask(singer, asked);
        if (plan == null)
        {
            Console.WriteLine($"Singers: not asked ({problem ?? $"{singer.Name} cannot say who would sing"}).");
            return;
        }
        // A line several scores sing is asked once for each and said once.
        var said = new HashSet<string>(StringComparer.Ordinal);
        string Where(LilySharp.Core.Audio.SingerAsk ask)
            => ask.Position >= 0 ? $"{inputPath}({LineCol(source, ask.Position)})" : $"{inputPath}: part '{ask.Part}'";
        foreach (var s in plan.Singers.Where(s => s.Voice == null))
        {
            string line = $"{Where(s.Asked)}: warning: {LilySharp.Core.Audio.SingerPlan.NotSung(s.Reason)}";
            if (said.Add(line))
                Console.WriteLine(line);
        }
        var sung = plan.Singers.Where(s => s.Voice != null).ToList();
        if (sung.Count > 0)
            Console.WriteLine("Singers:");
        foreach (var s in sung)
        {
            string line = $"  {(s.Asked.Position >= 0 ? $"line {LineColOf(source, s.Asked.Position).Line}: {s.Asked.Text}" : $"part '{s.Asked.Part}'")}"
                + $" -> {s.Voice}{(s.Note != null ? $" ({s.Note})" : "")}";
            if (said.Add(line))
                Console.WriteLine(line);
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Singers: not asked ({ex.Message}).");
    }
}

/// <summary>
/// Prints each note's resolved absolute pitch (written → resolved), making the
/// relative-octave chain's otherwise-invisible state visible so authors can spot
/// octave mistakes BEFORE rendering. Driven by `check --pitches`.
/// </summary>
static void PrintResolvedPitches(string source, SyntaxTree tree)
{
    // The SAME collect the validators run, because this report is only worth reading if
    // it resolves pitches the way the page will. It used to build its own bare
    // `new MeasureCollector().Collect(tree)` — no RenderSpec — and that is a different
    // answer, not a cheaper one: with no spec the relative-octave chain runs once through
    // the tree in source order, so a section's SECOND part block inherited the first
    // one's chain instead of starting at its own clef's anchor.
    //
    // ⚠️ It reported the bass part of `test/grandstaff-high-bass` starting at C6.
    // Swapping the two part blocks moved that to C4 while the rendered SVG stayed
    // character-identical (data-pos masked): the picture does not depend on the order,
    // the report did. That matters more than one wrong line, because RULES §5.3 判定法⑶
    // tells every session to run THIS command over a synthesized book before filing
    // anything about it.
    // EVERY score, not just the first, folded onto the WRITTEN position. Both halves of
    // that were measured over 300 books before being written:
    //   · first-score-only loses coverage — `test/cue-notes` reports 26 notes when all
    //     its scores are walked and 8 when only the first is
    //   · folding on position is what stops a tab book counting twice: `tab X` and
    //     `staff X` render the same written note, so without the fold every tab fixture
    //     doubled (e.g. tab-percent-repeat 0 -> 64 vs 0 -> 32)
    // A score that will not collect is skipped rather than fatal; the message below only
    // appears when NONE of them collected.
    var trace = LilySharp.Core.Semantics.ResolvedPitches.ForFile(tree);
    if (trace == null)
    {
        Console.WriteLine("(could not resolve pitches: no score collected — "
            + "fix the errors above first)");
        return;
    }

    // ⚠️ Name the scope. The answer is what the SCORES draw, so a part no score renders
    // is not in this list — a reader who wrote more notes than they see here has to be
    // told why rather than left to wonder. `ResolvedPitches` carries the rest of the
    // reasoning, and the measurements behind it.
    Console.WriteLine($"Resolved pitches ({trace.Count}) — as the scores render them:");
    foreach (var e in trace)
    {
        // The token's span starts at its leading trivia (indent/newline); advance
        // to the actual pitch so the line:col and written token line up.
        int p = e.Position;
        while (p < source.Length && char.IsWhiteSpace(source[p])) p++;
        var (line, col) = LineColOf(source, p);
        string written = LilySharp.Core.Semantics.ResolvedPitches.ReadPitchToken(source, p);
        Console.WriteLine($"  {line,4}:{col,-3} {written,-7} -> {e.Pitch}");
    }
    Console.WriteLine();
}

/// <summary>
/// Combines syntax-tree diagnostics with semantic-validator diagnostics
/// (e.g. undefined variable / phrase / section references).
/// </summary>
static IReadOnlyList<LilySharp.Core.Syntax.Diagnostic> CollectDiagnostics(
    SyntaxTree tree, IReadOnlyList<LilySharp.Core.Syntax.Diagnostic> usingDiagnostics,
    bool pageChecks = false)
{
    // Include resolution first: `using "x.lys"` naming a file that cannot be read is the
    // CAUSE of the undefined-part and undefined-section errors the validators are about to
    // report, and reading it first puts it above them.
    var combined = new List<LilySharp.Core.Syntax.Diagnostic>(usingDiagnostics);
    // Parser diagnostics plus every semantic validator (single shared registry, so
    // the CLI and the LSP can never diverge on which validators run).
    combined.AddRange(tree.Diagnostics);
    combined.AddRange(LilySharp.Core.Semantics.SemanticValidation.Run(tree));
    // The page checks (LYS4078) lay the score out, so `check` alone asks for them: an output
    // command is about to lay it out itself and would pay twice.
    if (pageChecks)
        combined.AddRange(LilySharp.Core.Semantics.SemanticValidation.RunPageChecks(tree));
    // What was written after the file for its printed singers is not the writer's to mend.
    return LilySharp.Core.Editing.SingerParts.Wanted(tree)
        ? LilySharp.Core.Editing.SingerParts.OwnOf(combined, tree.Text, tree.GetRoot())
        : combined;
}

/// <summary>
/// Prints every diagnostic (parser AND semantic) to stderr, then reports whether the
/// caller should abort. EVERY output path (svg/pdf/png/midi/xml/ly) goes through this,
/// so a semantic error — an undefined variable, a measure overflow — can't be silently
/// dropped for one format while it blocks another. Warnings are surfaced but don't abort.
/// </summary>
static bool ReportDiagnostics(
    SyntaxTree tree, IReadOnlyList<LilySharp.Core.Syntax.Diagnostic> usingDiagnostics)
{
    var all = CollectDiagnostics(tree, usingDiagnostics);
    if (all.Count == 0)
        return false;

    bool hasErrors = all.Any(d => d.Severity == LilySharp.Core.Syntax.DiagnosticSeverity.Error);
    Console.Error.WriteLine(hasErrors ? "Syntax errors:" : "Diagnostics:");
    foreach (var diag in all)
        Console.Error.WriteLine($"  ({LineCol(tree.Text, diag.Span.Start)}) {diag}");
    return hasErrors;
}

// ============ Layout Command ============

static int RunLayout(string[] args)
{
    if (WantsHelp(args))
    {
        Console.WriteLine("""
            Print a text summary of the engine's layout decisions

            Usage: lysc layout <input.lys>

            Shows, per score: the staves, the meter (with any mid-piece changes),
            the system count, which bars landed in each system, and where the line
            breaker split the music — the layout facts a source file does not reveal,
            so you can verify the result without rendering an image. (For resolved
            pitches, use 'check --pitches'.)

            By default the first score is reported; --all reports every score block.

            Options:
              --all            Report every score block (default: first only)
              -h, --help       Show this help

            Examples:
              lysc layout score.lys
              lysc layout --all multi-score.lys
            """);
        return 0;
    }

    var r = new CliParser(maxPositionals: 1)
        .Flag("all", "--all")
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, "layout");

    if (r.Positionals.Count == 0)
        return OptionError("Input file required", "layout");

    var inputPath = r.Positionals[0];
    if (!File.Exists(inputPath))
        return OptionError($"File not found: {inputPath}", "layout");

    bool allScores = r.Has("all");
    return RunOutputCommand(inputPath, null, tree =>
    {
        Console.Write(LilySharp.Core.Svg.LayoutReport.Generate(tree, allScores));
        return 0;
    });
}

// ============ Shared Utilities ============

// Read a .lys file and parse it, first resolving any `using "..."` directives
// (relative to the file) into one combined source. The main file is the prefix, so
// its diagnostic positions are unchanged.
// Usings are returned alongside the tree rather than stashed, because they cannot come
// from a semantic validator: deciding whether `using "x.lys"` resolves needs the base
// path and the file reader, and a SyntaxTree carries neither.
static (string Source, LilySharp.Core.Syntax.SyntaxTree Tree,
        IReadOnlyList<LilySharp.Core.Syntax.Diagnostic> UsingDiagnostics)
    LoadAndParse(string inputPath)
{
    var source = File.ReadAllText(inputPath);
    IReadOnlyList<LilySharp.Core.Syntax.Diagnostic> usingDiagnostics = [];
    if (LilySharp.Core.Parser.UsingExpander.HasUsings(source))
    {
        source = LilySharp.Core.Parser.UsingExpander.Expand(source, inputPath,
            p => File.Exists(p) ? File.ReadAllText(p) : null,
            out usingDiagnostics);
    }
    var tree = LilySharp.Core.Syntax.SyntaxTree.Parse(source);
    // The staff of what a named singer sings (`score { staff carol  lyrics carol }`) is written after the
    // file's own text, as an included file's is: one house, read by every output alike.
    if (LilySharp.Core.Editing.SingerParts.Wanted(tree))
    {
        string made = LilySharp.Core.Editing.SingerParts.Expand(source, tree, out var singerDiagnostics);
        usingDiagnostics = [.. usingDiagnostics, .. singerDiagnostics];
        if (!ReferenceEquals(made, source))
        {
            source = made;
            tree = LilySharp.Core.Syntax.SyntaxTree.Parse(source);
        }
    }
    return (source, tree, usingDiagnostics);
}

// The shared skeleton behind every file-output command: load+parse, surface
// diagnostics, validate an optional --score name, run the format-specific body, and
// turn any exception into "Error: <message>" / exit 1.
// scoreName == null skips score validation (formats without a --score option).
//
// BEST EFFORT, deliberately: an error is REPORTED and sets the exit code, but it does
// not stop the render. Severity and "may this produce output" are different questions,
// and most diagnostics answer only the first — an unsupported `override` (LYS1029), a
// stray token in a part header (LYS0025), a duplicate property (LYS7003) all leave a
// score that engraves perfectly. Refusing to write anything for those meant a reader
// porting a LilyPond file could not see one page until every unsupported line was gone.
// The parser recovers by dropping the tokens it cannot place, so what DID parse is what
// gets drawn. This is the policy the LSP preview has always had (GetSvg: "a tree with
// parse errors still renders ... the error text rides along for the preview's banner"),
// and the two now agree.
//
// What still stops: a render that THROWS (the catch below — no file is written), and a
// --score naming something the file does not define (nothing to draw).
// The exit code is unchanged, so scripts and CI still fail on an error.
static int RunOutputCommand(string inputPath, string? scoreName, Func<SyntaxTree, int> body,
    Func<string, string, SyntaxTree, SyntaxTree?>? reshape = null)
{
    try
    {
        var (source, tree, usingDiagnostics) = LoadAndParse(inputPath);
        bool hasErrors = ReportDiagnostics(tree, usingDiagnostics);
        // The file as the caller plays it (--order: one more form), once its own errors are said.
        if (reshape != null)
        {
            if (reshape(inputPath, source, tree) is not { } reshaped) return 1;
            tree = reshaped;
        }
        if (!ValidateScoreName(tree, scoreName)) return 1;
        int result = body(tree);
        if (hasErrors && result == 0)
            Console.Error.WriteLine(
                "  (written anyway, from the part of the file that parsed - fix the errors "
                + "above before trusting it)");
        return hasErrors ? 1 : result;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(CliParser.Verbose ? ex.ToString() : $"Error: {ex.Message}");
        return 1;
    }
}

// The console's account of one export (ScoreExport.Write): every file it wrote, the
// figures under it, the exporter's warnings. The writing itself is not the CLI's — the
// preview's Export button and the batch export write through the same home.
static int Report(ExportResult result)
{
    foreach (var file in result.Files)
        Console.WriteLine($"Created: {file}");
    foreach (var note in result.Notes)
        Console.WriteLine($"  {note}");
    foreach (var warning in result.Warnings)
        Console.WriteLine($"  warning: {warning}");
    return 0;
}

// ============ One form per file: the shape `midi`, `xml` and `ly` share ============
//
// A .mid, a .musicxml and a .ly each carry ONE arrangement, while a .lys may declare
// several (`form movement1 … form movement2 …`, each named by its own `score`). The page
// has had three doors to them since long before — `--score NAME`, `--all`, `--combined` —
// and these three had none: they wrote the primary form and said nothing about the rest.
// Decided 2026-08-17 (HANDOFF §3): warn, and give them `--score` / `--all` too.
//
// ⚠️ `--combined` is deliberately NOT here. Stacking movements onto one page is a
// LAYOUT (LilyPond's \book); a .mid holding three movements back to back is a different
// PIECE. LilyPond agrees by construction: two \score blocks with \midi { } write ts.mid
// and ts-1.mid, two files (2.26.0, measured 2026-08-17).
//
// ⚠️ The selector is a SCORE name and the unit written is its FORM, because that is what
// `--score` already means for svg/pdf/png — one word, one meaning. Two scores naming one
// form therefore write the same music under two names, exactly as svg does.
// The score's DECLARATION goes along too: its staves are not the form's (a book's
// `score`, `score both` and `score tab` share one form), and the ly
// twin engraves them. midi and xml write the form's music and take no staves from it.
static int RunFormOutput(
    string[] args, string verb, string defaultExt,
    Func<SyntaxTree, ScoreOutput, int> write)
{
    var r = OutputOptions()
        .Value("score", "--score requires a score name", "--score")
        .Parse(args);
    if (r.Error != null) return OptionError(r.Error, verb);

    return RunScoreOutputs(verb, r, defaultExt, (tree, output) =>
    {
        int rc = write(tree, output);
        // A file with no `score` block writes its primary form alone.
        if (rc == 0 && output.Score == null) WarnFormsLeftOut(tree);
        return rc;
    });
}

// ⚠️ "If you drop something, say so in Warnings" (HANDOFF §2F). One file is one form, so
// a scoreless book of several forms loses all but the primary one — in silence until
// 2026-08-17, when `lysc midi` on the tree's one three-movement book wrote 40 notes and
// reported nothing. A book with scores writes every score's form, so only this case is left.
static void WarnFormsLeftOut(SyntaxTree tree)
{
    var forms = LilySharp.Core.Semantics.ScoreForms.All(tree.GetRoot());
    if (forms.Count <= 1) return;
    var chosen = LilySharp.Core.Semantics.ScoreForms.Primary(tree.GetRoot());
    static string Label(LilySharp.Core.Syntax.FormDeclarationSyntax? f) => f is { NameText.Length: > 0 } ? $"'{f.NameText}'" : "the unnamed form";
    var left = forms.Where(f => !ReferenceEquals(f, chosen)).Select(Label).ToList();
    if (left.Count == 0) return;
    Console.WriteLine($"  warning: this file declares {forms.Count} forms and no score — "
        + $"wrote {Label(chosen)}, left out {string.Join(", ", left)} "
        + "(declare a score for each to write them all)");
}

// ============ Where the outputs go ============
//
// ★ AN OUTPUT IS NAMED FOR ITS BOOK, NEVER BY THE CALLER (user decision 2026-09-26):
// `<input stem>` for the unnamed score and `<input stem>-<name>` for every other one
// (RenderSpec.ResolveOutputStem), in the folder `-d/--out-dir` names — the input's own
// folder when it names none. Every score is written unless `--score` picks one. A name typed
// on the command line could say anything; this one always says which book and which score a
// file came from. And the old default wrote the FIRST score only: 92 of the owner's 332 bass
// books declare two to four (`score`, `"both"`, `"tab"`), and `pdf`/`png` had no way to
// write the rest at all.

// The options every file-writing command shares: the input, and the folder.
static CliParser OutputOptions() => new CliParser(maxPositionals: 1)
    .Value("out-dir", "-d requires a folder", "-d", "--out-dir");

// The input, and the folder the outputs go to ("" = the working directory, for an input
// named without one — the file then lands beside it, as it always did).
static (string? Input, string? Dir, string? Error) ResolveOutputs(CliParser.Result r)
{
    if (r.Positionals.Count == 0)
        return (null, null, "Input file required");
    string input = r.Positionals[0];
    if (!File.Exists(input))
        return (null, null, $"File not found: {input}");
    return (input, r.Get("out-dir") ?? Path.GetDirectoryName(input) ?? "", null);
}

// `<dir>/<input stem><ext>`, making the folder — the one name an output that is not a
// score's (vsqx, a --combined stack) can have.
static string OutputPathFor(string input, string dir, string ext)
{
    if (dir.Length > 0) Directory.CreateDirectory(dir);
    return Path.Combine(dir, Path.GetFileNameWithoutExtension(input) + ext);
}

// Writes every score (or the one --score names) through `write`, one fixed name each.
static int RunScoreOutputs(string verb, CliParser.Result r, string ext,
    Func<SyntaxTree, ScoreOutput, int> write, Func<string, string, SyntaxTree, SyntaxTree?>? reshape = null)
{
    var (input, dir, error) = ResolveOutputs(r);
    if (error != null) return OptionError(error, verb);
    string? scoreName = r.Get("score");
    return RunOutputCommand(input!, scoreName, tree =>
    {
        var outputs = ScoreOutputs(tree, input!, dir!, scoreName, ext);
        if (outputs == null) return 1;
        foreach (var output in outputs)
        {
            int rc = write(tree, output);
            if (rc != 0) return rc;
        }
        return 0;
    }, reshape);
}

static List<ScoreOutput>? ScoreOutputs(SyntaxTree tree, string input, string dir, string? scoreName, string ext)
{
    var scores = scoreName == null
        ? LilySharp.Core.Svg.Collector.RenderSpecParser.FindAllDeclared(tree).ToList()
        : LilySharp.Core.Svg.Collector.RenderSpecParser.FindDeclaredByName(tree, scoreName) is { } one
            ? [one]
            : [];
    if (dir.Length > 0) Directory.CreateDirectory(dir);
    string stem = Path.GetFileNameWithoutExtension(input);
    if (scores.Count == 0)
        return [new ScoreOutput(Path.Combine(dir, stem + ext), null)];

    var outputs = scores
        .Select(s => new ScoreOutput(Path.Combine(dir, s.Spec.ResolveOutputStem(stem) + ext), (s.Declaration, s.Spec)))
        .ToList();
    // Two scores with one name would write one file twice, the second over the first.
    var clash = outputs.GroupBy(o => o.Path, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
    if (clash != null)
    {
        Console.Error.WriteLine($"Error: {clash.Count()} scores would all be written to {clash.Key} — "
            + "give each its own name (score tab).");
        return null;
    }
    return outputs;
}

// 1-based (line, column) for a source offset.
static (int Line, int Col) LineColOf(string text, int offset)
{
    int line = 1, col = 1;
    int n = Math.Min(offset, text.Length);
    for (int i = 0; i < n; i++)
    {
        if (text[i] == '\n') { line++; col = 1; }
        else col++;
    }
    return (line, col);
}

// "line,column" for a source offset — every human-facing diagnostic prints this
// instead of the raw byte offset.
static string LineCol(string text, int offset)
{
    var (line, col) = LineColOf(text, offset);
    return $"{line},{col}";
}

/// <summary>One output of one score: where it goes, and the score with its declaration
/// (null for a file with no <c>score</c> block, which writes its one rendering under the
/// input's own stem) — what ScoreExport.Write takes.</summary>
sealed record ScoreOutput(string Path,
    (LilySharp.Core.Syntax.RenderDeclarationSyntax Declaration, LilySharp.Core.Svg.Collector.RenderSpec Spec)? Score);

/// <summary>The order and tempo a caller asked a song to be played in (<c>--order</c>, <c>--tempo</c>),
/// or why the asking was wrong. <see cref="Form"/> is the asked order's form in the tree
/// <see cref="Reshape"/> made, set when it runs.</summary>
sealed class PlayRequest(IReadOnlyList<string>? order, double? tempo, string? error)
{
    public IReadOnlyList<string>? Order { get; } = order;
    public double? Tempo { get; } = tempo;
    public string? Error { get; } = error;
    public LilySharp.Core.Syntax.FormDeclarationSyntax? Form { get; private set; }

    /// <summary>The file with the asked order written in (null when nothing was asked: the file as it is).</summary>
    public Func<string, string, LilySharp.Core.Syntax.SyntaxTree, LilySharp.Core.Syntax.SyntaxTree?>? Reshape => Order == null ? null : (input, source, tree) =>
    {
        if (SongReading.WithOrder(source, tree, Order, System.IO.Path.GetFileName(input), out string? problem) is not { } ordered)
        {
            Console.Error.WriteLine($"Error: --order: {problem}");
            return null;
        }
        Form = ordered.Form;
        return ordered.Tree;
    };

    public ExportOptions Options() => new() { PlayForm = Form, Tempo = Tempo };
}

/// <summary>What <c>lysc check</c> does with a <c>@todo</c> mark (LYS4026):
/// <c>--todo-as-error</c>, <c>--no-todo</c>, or the information it is.</summary>
enum TodoReport { AsInfo, AsError, Silent }
