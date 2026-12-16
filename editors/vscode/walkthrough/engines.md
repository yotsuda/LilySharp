# A singing voice

## The quickest start: Download a Voice

**Download a Voice** fetches a voice whose terms let Cantoria fetch it, and sets its folder: it sings
on any computer, with no GPU and nothing else to install. Told the words' language, it stars the
voice this computer sings that language fast with — on a computer with no GPU, NIT SONG070 F001, a
5 MB Japanese voice (CC BY 3.0) that Cantoria's own Sinsy sings. Its voice is plainer than the
engines' below; once it is in, the preview's Play sings at once.

**Singing Japanese for the first time?** Choose **NIT SONG070 F001** in **Cantoria: Download a
Voice…**: about 5 MB, with no engine to install and no GPU. A work you publish with it credits it
(CC BY 3.0).

## An engine of your own

One engine is enough. Each is its makers' work, downloaded from them and used under their
terms: nothing here comes with Lily# or Cantoria.

**A GPU makes the difference.** NEUTRINO sings on an NVIDIA GPU, and a DiffSinger voice on any
DirectX 12 GPU on Windows: there 43 seconds of song are sung in about 7. With no such GPU a voice
sings on the processor, and NEUTRINO then takes several times as long as the song itself: on a
laptop with Intel graphics it sang a 36-second part in about 2¼ minutes with the package that has
the tuning tool, and 4 with the plain one. Sinsy and UTAU voicebanks need no GPU. What was sung is
kept, so after the first time only a phrase you change is sung again. On a slow PC, have the editor
sing only when you press ▶: in the settings, search for `prepareSinging` and choose **onPlay**.

| Engine | What it is | Sings |
|---|---|---|
| **[DiffSinger](https://github.com/openvpi/DiffSinger)** | Voices published one by one by their authors, as folders | Japanese, and English, Chinese or Korean where the voice has a dictionary for them |
| **NEUTRINO** | For a computer that has the older Tau v3.2.x already. Windows only | Japanese |
| **[Sinsy](http://sinsy.sourceforge.net/)** | Inside Cantoria: nothing to install. Its voice comes by Download a Voice | Japanese |
| **UTAU voicebanks** | Folders of recordings, sung by Cantoria itself: no UTAU program | Japanese, and English, Chinese or Korean with a voicebank made for them |
| **[VOICEVOX](https://voicevox.hiroshiba.jp/)** | One download, many voices | Japanese |

## DiffSinger

1. Make a folder for voices, `C:\voices` for one.
2. Download a voice in the OpenUtau format from its author, and read the author's terms.
   Unpack it into that folder, so that the voice is a folder of its own holding a
   `dsconfig.yaml`: `C:\voices\TIGER\dsconfig.yaml`. The `Singers` folder of
   [OpenUtau](https://github.com/stakira/OpenUtau), if you have one, is such a folder already.
3. Choose `C:\voices` with **Choose DiffSinger Voices Folder**. (OpenUtau's own `Singers`
   folder is found by **Find Engines on This Computer**.)
4. If the voice has no `dsvocoder` folder of its own, it needs a vocoder, the part that
   turns what the voice computes into sound. Download the `.oudep` file its readme names
   (the usual one is `nsf_hifigan`, among the DiffSinger community's
   [vocoders](https://github.com/openvpi/vocoders)), rename it to `.zip`, unpack it into a folder, and run **Cantoria: Choose
   Vocoder Folder… (DiffSinger)** from the command palette. Lily# tells you when a voice
   you chose needs one.

## NEUTRINO

These steps are for a computer that already has the older NEUTRINO Tau v3.2.x, which Cantoria
drives. Its makers stopped handing it out in November 2026, and the new Windows beta published on
December 15, 2026 has not been tried with Cantoria yet. To start singing Japanese, take
**NIT SONG070 F001** with **Download a Voice** (above).

1. Choose the folder of your Tau v3.2.x that holds `bin`, `model` and `settings` with **Choose
   NEUTRINO Folder** (in the package with the tuning tool, 調声支援ツール同梱版, the inner folder
   `NEUTRINO 調声支援ツール`). That package keeps the voice loaded, so a phrase you change is sung
   again in well under a second; the plain package sings too, but loads the voice for every phrase.
2. A voice you have for it (its **v3 Tau** version) goes under NEUTRINO's `model` folder: the
   folder that holds `info.toml`.

## Sinsy

Sinsy is built into Cantoria. **Download a Voice** puts its voice into `~/Cantoria/Sinsy`; another
`.htsvoice` goes there too, or into the folder the setting `cantoria.sinsy.voicesFolder` names. A
voice sings only the range it was trained on: a phrase below it is sung higher and moved back down.

## UTAU voicebanks

1. Download a voicebank from its author, and read the author's terms: a folder with an `oto.ini`.
   Japanese banks of every kind are sung (VCV, CVVC, CV); an English, Chinese or Korean bank sings
   that language.
2. Put its folder into `~/Cantoria/UTAU`, or into a folder of your own and choose that folder
   with **Choose UTAU Voicebanks Folder**. The `Singers` folder of OpenUtau, if its voicebanks
   are there, is found by **Find Engines on This Computer**.

## VOICEVOX

1. Download VOICEVOX from [voicevox.hiroshiba.jp](https://voicevox.hiroshiba.jp/) and install it,
   or unpack its zip. Each
   character has terms of its own, and a published work credits `VOICEVOX:name`.
2. Press **Find Engines on This Computer**: an installed VOICEVOX is found where its installer
   left it. If you unpacked the zip somewhere of your own, choose the folder that holds
   `vv-engine` with **Choose VOICEVOX Folder**. Cantoria then starts the engine when one of its
   voices is needed and stops it when VS Code closes. With VOICEVOX itself open, its voices are
   found with no folder chosen.
