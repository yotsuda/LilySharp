# テンポの地図を DAW に渡す（設計メモ）

2026-11-28。オーナーの最終目標「DAW 主導の再生」（`mix-engine-design.md` §0）の前提。オーナー「着手して」。

## 1. 何が問題か

DAW 主導の再生では、DAW のタイムライン（小節・拍・テンポ）と Lily# の曲の時間が一致していなければならない。
Dorico の回避策（MTC を送って Cubase を従わせる）が破綻するのは、**テンポの変化が DAW に渡らない**ところ
（`mix-engine-design.md` §0 の調査）。Lily# が同じ所で詰まらないように、渡し方を先に決める。

## 2. 読んだ事実

- Lily# の時間はすべて **MIDI の指揮者トラックのテンポの事象**で表されている。書いた `tempo`、`@rit`／`@rall`／`@accel`
  （16 分音符ごとの段階のテンポ）、フェルマータ（その区間のテンポを 2/3＝時間を 1.5 倍）——どれも音符の長さではなく
  テンポで（`expressive-tempo-design.md` §2・`MidiExporter.ApplyExpressiveTempo`）。反復は演奏順に展開済み。
- 音符の位置は tick（四分音符 = `TicksPerQuarterNote`）。**tick ＝四分音符の位置**は、テンポに依らない。
- 拍子は指揮者トラックの拍子の事象。曲頭の弱起は、書き出す `.mid` では「弱起の長さの拍子の小節」で表す
  （`MidiForFile.Shape`。`.mid` には partial が無く、どの読み手も tick 0 から小節を数えるため）。
- 小節線の位置は `MidiFile.BarTicks`（全パート・反復展開後）、セクションの始まりは `MidiFile.SectionStarts`。
  どちらもファイルには書いていなかった。

## 3. 原則

1. **Lily# と DAW が共有する座標は「四分音符の位置」（DAW の PPQ）であって、秒ではない。**
   Link のプラグインは DAW から再生位置を PPQ でもらえる（VST3 の `ProcessContext.projectTimeMusic`、CLAP の
   `clap_event_transport.song_pos_beats`）。プラグインが PPQ で Lily# の音符を引けば、音符は DAW の拍に乗る。
   どれだけ速く進むかは DAW のテンポの地図が決める。
2. **だから DAW のテンポの地図を Lily# のものと同じにすればよい。** Lily# の指揮者トラック（テンポ・拍子・調）を、
   変わったときに DAW に読み込ませる。プラグインは DAW のテンポを書き換えられない（VST3 にも CLAP にもその道は無い）
   ので、**読み込ませる**のが基本で、DAW ごとの自動化は後から足す。
3. **DAW の小節線は Lily# の小節線と一致させる。** 弱起、途中の `partial`、反復の括弧で長さの違う小節は、その長さの
   拍子の小節として渡す。
4. **反復は展開したタイムライン**（演奏順）。DAW の小節番号は Lily# の印刷の小節番号とずれる＝**セクションの印**
   （マーカー）で対応が分かるようにする。

## 4. 渡し方（順に作る）

| 段 | 道 | 中身 | 状態 |
|---|---|---|---|
| 1 | **テンポの地図の `.mid`**（音符なし・指揮者トラックだけ） | テンポ（rit.・フェルマータ込み）・拍子（弱起と不規則な小節は短い拍子）・調・セクションのマーカー（FF 06） | **この便で作る** |
| 2 | Link のプラグインが DAW のテンポの地図と照合 | 再生のたびに DAW のテンポと拍子（ホストが渡す）を Lily# の地図と比べ、違えば「テンポの地図が楽譜と違う——読み込み直して」と出す。地図の指紋（ハッシュ）で変更も分かる | Link の設計と一緒 |
| 3 | DAWproject の書き出し | テンポの自動化・拍子・マーカー（Bitwig・Studio One・Cubase 14 以降が読む） | ステムの書き出しと一緒 |
| 4 | DAW ごとの自動の書き込み | Reaper の ReaScript（`SetTempoTimeSigMarker`）など、書ける DAW だけ地図を直接書く | **REAPER は実装済み**（§7・2026-11-29） |
| — | MIDI クロック（済み） | DAW が Lily# に付いて来る逆向きの道。DAW 主導ではない | `playback-design.md` §6 |

- 段 1 で作るものは、どの DAW でも「MIDI ファイルを読み込む」だけで使える。DAW ごとの読み込み方（テンポの地図を
  取り込むかを訊く DAW、訊かずに取り込む DAW）は §6 の未確認。
- 練習の Tempo（プレビューの速さ）は聴く人の設定＝渡さない。DAW 側では DAW の再生速度で同じことをする。

## 5. 段 1 の形（この便）

- **形式 `tempomap`**（`ScoreExport`）: 拡張子 `.tempo.mid`。トラック 1 本（名前 `Tempo`）。中身は書き出す `.mid` と
  同じ規則（`MidiForFile.Shape` の弱起の扱い）に、次の 2 つを足す:
  - **不規則な小節**: `BarTicks` の小節線の間の長さが拍子の長さと違う小節（途中の `partial`・括弧の小節など）は、その長さの
    拍子（分母は 4・8・16・32 のうち割り切れる最初のもの）の小節にし、次の小節線で元の拍子に戻す。曲の最後の小節は触らない
    （DAW には小節の終わりが無い）。
  - **セクションのマーカー**（meta 0x06）: `SectionStarts` の各セクションの始まりに、その名前。反復で同じセクションが
    2 回来れば 2 回。
- 入口: エディタのプレビューの Export で MIDI を選んだとき「曲全体（音符とテンポ）／DAW 向けのテンポの地図（音符なし）」を
  選ぶ。CLI は `lysc midi --tempo-map`（`.tempo.mid` を書く）。
- ~~書き出す普通の `.mid` には足さない~~ → **普通の `.mid` にも入れた**（同日・REAPER で確かめた後の Claude の判断）:
  不規則な小節の拍子とセクションのマーカーは `MidiForFile.Shape`（書き出す `.mid` の共通の形）がつける＝
  テンポの地図はその指揮者の部分＋`End` のマーカー。理由は §6 の REAPER の結果（普通の `.mid` で小節が 1 つずれた）。

## 6. DAW での確かめ

### REAPER 7.86（2026-11-28・Lab `sessions/p1426/reaper`・評価版・Windows）

ReaScript（`import-tempo-map.lua`）で新しいプロジェクトに `.mid` を挿入し、プロジェクトのテンポと拍子の印・マーカー・
小節の頭の秒を読んだ。挿入すると **「MIDI File Import」の画面**が出る: `Expand MIDI tracks to new REAPER tracks`・
`Import MIDI tempo map to project tempo map at 1.1.00`・`Import MIDI markers/cues as project markers`——**3 つとも既定でオフ**。
テンポとマーカーにチェックを入れて OK（`import.ps1` が画面を押す）。

- **テンポの地図の `.tempo.mid`**: テンポと拍子の印 38 個がそのまま入る——弱起 1/4 → 3/4、フェルマータの 80bpm（120 の 2/3）、
  rit. の 16 分音符ごとの段階（間引かれない）、96 への戻り、途中の短い小節の 2/4 → 3/4。マーカー Intro・Verse・Turn・Verse・End が
  小節 1・4・8・10・14。**REAPER の小節の頭 13 個が Lily# の音の出だしの秒と 0.5 ms 以内で全部一致**（Lily# の `.mid` を mido で読んだ秒）。
  弱起の小節は REAPER の小節 1。
- **普通の `.mid`（音符つき）、変更前**: テンポは同じく入ったが、途中の短い小節の拍子が無く、**その後の小節が REAPER では 1 つずれた**
  （2 回目の Verse の rit. が、地図では 12 小節目 2 拍目、REAPER では 11 小節目 2.25 拍目）。マーカーも無かった。
  ⇒ §5 のとおり普通の `.mid` にも入れた。変更後は地図と同じ拍子・マーカー・小節の頭になった。
- 1 回目の起動だけ、テンポの地図の挿入が何も言わずに失敗した（`InsertMedia` が 0）。2 回目からは同じファイルが入る＝初回起動の状態
  と考える（type 0 と空のトラックを足した形も試したが、どれも同じく入った＝形の問題ではない）。

### REAPER を Lily# に従わせる同期（MIDI クロック・MTC）＝動かなかった（2026-11-29・オーナーと一緒に）

逆向きの補助の道（Lily# が主導・REAPER が従う）。**どの形でも REAPER の再生位置は 0 のまま動かなかった**。

- 前提として確かめたこと: loopMIDI の入力を有効にした後、REAPER は音符・Start・Stop を受けている（`MIDI_GetRecentInputEvent`。クロックと SPP はこの記録に残らない作り）。同期の設定（Enable synchronization・Playback・Start playback on valid timecode when stopped）はプロジェクトの `SMPTESYNC` に保存され（7 つ目の数の 0x40 が SPP／MTC の別）、入切のアクション 40620 はオン、音声デバイスは WaveOut で動作中、同期を外せば普通に再生は進む。
- 試したもの: SPP 0 → Start → クロック 2〜8 秒 → Stop／Start の前からクロック 2 秒／SPP 0 と 32 で Continue／1 拍ごとに SPP を送り直す／REAPER の再生を先に押して待たせる（待つ状態にはなるが位置が進まない）／MTC（full frame の SysEx ＋ 30fps の quarter frame、6 秒と 120 秒）。
- Lily# が正しく出していることは loopMIDI の受け側の記録で確かめた。原因は REAPER 側（画面から見えない設定か挙動）＝**未解決のまま止めた**（オーナー判断「1 からやって」＝段 4 へ）。REAPER のフォーラムにも「MIDI クロックの受け手としてはロックが遅いか、全くロックしない」という報告がある（公式フォーラムはボット対策で自動では読めなかった）。
- 途中で REAPER が二重に起動し、空のプロジェクトで試していた時間がある（`-nonewinst` で渡したつもりのスクリプトが新しい起動を作った）。プロジェクトを開いている起動が 1 つだけかを、まず `EnumProjects` で確かめること。
- Lily# の MIDI クロックの送信は、クロックを素直に受ける DAW や機材のために残す。

### 未確認

- Cubase・Studio One・Logic・Bitwig・Ableton の取り込み方。Ableton はテンポの地図を取り込まないかもしれない（記憶だけ）。

## 7. 段 4: REAPER のスクリプト（2026-11-29・オーナー「1 からやって」）

- **形式 `reaper`**（`.reaper.lua`・`Midi.ReaperTempoScript`）: テンポの地図（`TempoMapForDaw` と同じもの）を、REAPER で開いて
  いるプロジェクトに書き込む ReaScript（Lua・UTF-8・BOM なし）。REAPER で Actions › ReaScript › Run…、または
  `reaper.exe -nonewinst FILE.lua`。読み込みの画面（テンポとマーカーが既定でオフ）が要らない。Lily# 本体は REAPER を起動しない
  （テキストを書くだけ＝ネイティブを持たない方針のまま）。入口は `lysc midi --reaper-script` と、エディタの Export → MIDI →
  「Tempo map as a REAPER script」。
- **場所はすべて四分音符**（§3 の原則）。REAPER が作りかけの地図で秒に直す（`TimeMap_QNToTime_abs`）。⚠️ 最初は秒（百万分の 1 で丸め）で
  置き、小節線の上のマーカーがわずかに手前に落ちて前の小節に数えられた（Turn が 8 小節目でなく 7 小節目）＝四分音符に替えて直った。
- **テンポと拍子の印は丸ごと置き換え**。テンポの変化ごとに 1 つ（拍子が変わる所では拍子も・変わらない所は 0）。
- **マーカーは自分が書いたものだけ置き換え**: 書いたマーカーの番号と名前をプロジェクトに残し（`SetProjExtState("LilySharp", "markers")`）、
  次の実行で両方が一致するものだけ消す。⚠️ 最初は `AddProjectMarker2` の戻り値を番号として消し、ユーザーのマーカーを消した
  （戻り値は番号ではなかった）＝追加の後に場所と名前で番号を探す形に直った。
- Undo 1 回で全部戻る（`Undo_BeginBlock2`／`Undo_EndBlock2`）。
- **確かめ**（REAPER 7.86・Lab `sessions/p1426/reaper`）: 新しいプロジェクトのタブにユーザーのマーカー「mine」を置き、スクリプトを 2 回実行 →
  テンポと拍子の印 38 個が MIDI ファイルの取り込みと同じ・小節の頭 16 個が同じ・マーカー Intro・Verse・Turn・Verse・End が小節 1・4・8・10・14・
  「mine」は残り、Lily# のマーカーは積み重ならない。網 `TempoMapForDawTests`（四分音符の場所・行の数・Lua の文字列・BOM なし）。
- 未: Undo を画面で押すこと（`MANUAL-CHECKS`）・Mac の REAPER。
- **オーナーが実機で実行**（2026-11-29）: koyoi の書き出しを REAPER で Run → コンソールに「written into the unsaved project - 1 tempo / meter
  marker(s), 15 section marker(s)」。⚠️ 最初は確認用に残っていた別のタブ（選択中）に書き込まれ「何も起きない」と見えた＝コンソールに書き込み先を
  出すようにした（`141d312f4`）。その上に普通の `.mid` を置くと「それっぽい感じ」（オーナー）。
- **音は出せなかった＝オーナー判断でスキップ**（2026-11-29「画面にボタンが多すぎて、操作がとても難しいね」）: MIDI のトラックに音源が無い。
  音源を付ける（ReaSynth・VSTi）か MIDI の出力を GS Wavetable に向けるには、Preferences の MIDI Outputs・トラックの IO（ルーティング）・
  FX と、画面の操作がいくつも要る。⇒ **Link の設計への入力**: 楽譜から来る利用者に DAW の配線を手でさせない。Lily# の側で DAW の準備まで
  自動で行う（REAPER ならテンポの地図と同じくスクリプトで、パートごとのトラック・音源・MIDI の受け口・出力までまとめて作る）。
