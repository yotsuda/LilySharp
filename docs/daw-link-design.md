# Lily# Link — DAW 主導の再生（設計メモ）

2026-11-29。オーナーの最終目標（`mix-engine-design.md` §0「DAW 主導の再生」）の本体。前提はオーナー決定:
**DAW との協業を軸にする／ネイティブの部分は別の拡張／VST3 から作る・開発は REAPER・確かめは Cubase**。
テンポの地図の渡し方は `daw-tempo-map-design.md`（段 1・4 は実装済み）。

## 1. できるようになること（オーナーと確かめた姿）

- **準備は一度**: VS Code で「DAW に送る」→ DAW のプロジェクトに、パートごとのトラック（各トラックに Link のプラグイン）・
  テンポの地図・セクションのマーカーが入る。利用者は各トラックの音源を選ぶだけ。DAW の配線を手でさせない
  （REAPER で音を出すのに画面の操作がいくつも要り、オーナーが「難しい」とスキップした＝`daw-tempo-map-design.md` §7）。
- **DAW の ▶**: DAW が主導。各トラックの Link が、DAW の再生位置（四分音符）にあるそのパートの音符を、そのトラックの音源へ流す。
- **VS Code で .lys を直す**: 書き出しも読み込みも無し。止めて押し直せば直したとおり。再生中でも、少し先の音から新しい内容で鳴る。
- **楽譜が付いて来る**: DAW の再生位置が、プレビューの楽譜とテキストで光る。
- **歌声**: Cantoria の歌声を Link が音声として DAW のトラックに出す（後の段）。
- 分担: 音符・歌詞・強弱・アーティキュレーション・テンポ・構成・パートの増減は Lily#。音源・音色・ミックス・エフェクト・録音・最終の書き出しは DAW。

## 2. 部品

```
 VS Code ───────────────────────────────────────────┐        DAW (REAPER / Cubase)
 │ Lily# 拡張 ── 言語サーバー（楽譜の計算）          │        ┌──────────────────────────┐
 │    │ exports の API（§4・約束）                    │        │ トラック: lead            │
 │ Link 拡張（別の拡張・TS）                         │ local  │   Lily# Link (VST3) ─MIDI─▶ 音源 │
 │    ・Lily# の API を呼ぶ                          │◀──────▶│ トラック: bass            │
 │    ・ローカルのサーバー（§5）                     │ socket │   Lily# Link (VST3) ─MIDI─▶ 音源 │
 │    ・DAW の準備（REAPER のスクリプト・DAWproject）│        └──────────────────────────┘
 └──────────────────────────────────────────────────┘
```

- **Lily# 本体**（この repo）: 楽譜を「四分音符の位置の音符」として出す API を約束する（§4）。ネイティブのバイナリは持たない。
- **Link 拡張**（別の repo・VS Code の拡張・TypeScript）: Lily# の API を呼び、DAW のプラグインとローカルの通信路で話す。DAW の準備
  （REAPER はスクリプト、Cubase は DAWproject）もここ。プラグインのインストールもここ（VSIX にプラグインの OS ごとのバイナリを同梱）。
- **Link プラグイン**（同じ別の repo・C++・VST3 SDK 3.8 ＝ MIT）: DAW の各トラックに 1 つ。状態に「どの文書・どの score・どのパート」を持つ。
  Cantoria・Orecchiante と同じく、Lily# 本体の外で育つ。

## 3. 原則

1. **座標は四分音符の位置（PPQ）**。プラグインは DAW から PPQ をもらう（VST3 の `ProcessContext.projectTimeMusic`）。音符は PPQ で引く
   ＝DAW のテンポがどうであれ、音符は DAW の拍に乗る。速さは DAW のテンポの地図が決める（それを Lily# のものに揃えるのが
   `daw-tempo-map-design.md`）。
2. **音声の処理の流れ（オーディオスレッド）は待たない**。プラグインは、そのパートの音符の写し（スナップショット）を手元に持ち、再生中は
   それだけを読む。新しい写しは別のスレッドで受け取り、入れ替えは一瞬（ポインタの差し替え）。1 ブロックごとに Lily# に訊きに行かない。
3. **写しは Lily# から押し出す**（push）。文書が変わって楽譜が落ち着いたら、Link 拡張が各パートの新しい写しを、そのパートのプラグインへ送る。
   パート 1 つの音符は多くて数千＝毎回まるごと送ってよい。版の番号つき。
4. **再生中の入れ替え**: 鳴っている音は、古い写しの終わりまで鳴らして離す（入れ替えで音が途切れたり二重に鳴ったりしない）。まだ鳴らしていない
   音は新しい写しから。プレビューの「再生中の書き換えがすぐ聞こえる」（`transport-mixer-design.md` §15）と同じ考え方。
5. **テンポは即時でなくてよい**（オーナーと確かめた制約）。プラグインは DAW のテンポを書けない。食い違いは知らせ、REAPER なら自動で直す（§7）。

## 4. Lily# 本体が約束する API（Link 拡張が呼ぶ）

Shosa の stems API（`stems-api-design.md`・`stemsVersion`）と同じく、拡張の exports で出し、版を持ち、文書と網で固定する。

```ts
interface LilySharpLinkApi {
  linkVersion: 2;
  /** 文書の score が鳴らすパート（DAW のトラックになるもの）: 名前・既定のチャンネル（midiChannel 込み）・GM の音色・歌うか。 */
  parts(uri: string, score?: string): Promise<LinkPart[]>;
  /** パート 1 つの写し: 四分音符の位置の音符（反復は演奏順に展開）、CC（ペダル・後で強弱やキースイッチ）、版。 */
  partNotes(uri: string, score: string | undefined, part: string): Promise<LinkPartNotes>;
  /** テンポの地図（四分音符の位置ごとのテンポと拍子）と、その指紋（照合用・§7）。 */
  tempoMap(uri: string, score?: string): Promise<LinkTempoMap>;
  /** 文書の楽譜が変わったとき（落ち着いてから）: どのパートの写しが変わったか、テンポの地図が変わったか。 */
  onDidChange(listener: (e: { uri: string; parts: string[]; tempoChanged: boolean }) => void): Disposable;
  /** DAW の再生位置（四分音符）をプレビューに伝える＝楽譜とテキストが光る（§6）。 */
  follow(uri: string, score: string | undefined, q: number | null): void;
}
interface LinkNote { q: number; len: number; key: number; vel: number; ch: number; bend?: number }   // q・len は四分音符
```

- **linkVersion 2（2026-12-04・オーナー決定「内部の識別子も直してしまいたい」＝画面の Audio に揃える）**: 録音の窓口 `recording(uri, { score? })` → `audio(uri, { score? })`、型 `LinkRecording` → `LinkAudio`、ミキサーの線の `Kind` `recording` → `audio`。形はほかに変えていない。旧名は受け付けない（Suonatore は 2 だけを読む）。
- **`lysc link`（2026-12-28・第1449・Suonatore の依頼 20＝Cattedra の VST の WAV のため）**: 同じ `song()` をエディタなしで＝`lysc link <file> [--score] [--order] [--tempo]` が `LinkSong.FromFile`（開いていないファイルを `song()` が読むのと同じ＝`using`→歌い手の譜）を JSON（PascalCase のまま）で出し、先頭に `LinkVersion`（`LinkSong.Version`＝拡張の `LINK_VERSION`・`CliLinkTests` が両方を縛る）。`--order`／`--tempo` は `lysc wav` と同じ（`SongReading.WithOrder`・`Retime`）。読めない曲も JSON・exit 0（`Error`）。`lysc --version --json` にも `linkVersion`。
- **L0 で実装した形（2026-11-29）**: 上の案を簡単にした＝`linkVersion: 1`・`song(uri, { score? })`（全パート＝score に無いものも・既定のミュート `Muted`・パートの一覧・各パートの音符
  `{ Q, Len, Key, Vel, Ch, Bend }`・ペダル・テンポ・拍子・マーカー・終わり・テンポの指紋 `TempoKey` を 1 回で）・`onDidChangeSong`（編集が 300 ms
  落ち着いたら・保存でも）。パートごとに分けて訊く形はやめた（1 曲の音符は多くて数万＝まとめて返してよい）。`follow` は L3 へ（プレビューに
  「外から来た位置で光らせる」仕組みが要る）。Core `Playback.LinkSong`・要求 `lilysharp/link/song`（開いている文書、または `path` のファイル）・
  拡張 `link.ts`。テンポ・拍子・マーカーは `TempoMapForDaw`（REAPER のスクリプトと同じもの）。網 `LinkSongTests`（`.mid` と同じ音符・
  チャンネル・音色、`midiChannel`、テンポの地図、指紋は音符を直しても同じでテンポを直すと変わる、score に無いパート、エラー、要求）・
  `link.test.ts`。実物の VS Code で別の拡張の道（`getExtension('yotsuda.lilysharp').exports`）から確かめた（Lab `sessions/p1426/link-e2e`: 
  閉じたファイル・四分音符・編集の約 0.37 秒後に知らせ・保存前の編集が入る・指紋は変わらない）。⚠️ テンポはマイクロ秒を通る（90 → 90.00009）＝比べるときは幅を持たせる。
- 中身は言語サーバーの新しい要求で作る（再生の答えの `PlaybackNote` は秒＝練習のテンポや録音への合わせが入る。Link には要らない）。
  MIDI の書き出し（`MidiExporter`）の tick を `TicksPerQuarterNote` で割れば四分音符＝**`.mid` と同じ音符・同じチャンネル・同じ音色**。
- 練習の Tempo・ミュート・ソロ・`mix { }` は Link に渡さない。DAW のミキサーとトランスポートが主（オーナーと確かめた方針の推し）。
- **パートの VST3 の音色 `sound "PLUGIN/SOUND"`（2026-12-01・オーナーの決定）**: DAW なしで VST3 の音源を鳴らす試作（Suonatore の
  `docs/host-design.md`）から。パートの見出しに `sound "HALion Sonic/Solo Violin"`（歌唱の `singer "engine/name"` と揃えた・最初の `/` で
  切る・音源だけなら `sound "HALion Sonic"`）。**読むのは Suonatore だけ**＝プレビュー・`.mid`・書き出しは GM の音色のまま。
  - 本体: `PartHeaderDefaults.SoundProperty`・`SoundOf`・検証（`SymbolCaseValidator`: 引用した値 1 つ・音源の名前が空でない）・
    `LinkPart.Sound`（song に入る）・補完の説明・`GRAMMAR.md`・`GRAMMAR_FOR_LLM.md`・色付け。
  - 送りキー: `sound` の上の Ctrl+Shift+Up / Down（PageUp / PageDown）は編集を作らず `StepResult.Sound`（`SoundStep`: 文字列の場所・値・
    パート・向き）を返す → 拡張が exports の `setSoundStepper` で登録された Suonatore に次の音色を訊いて書く。音色の一覧（保存した
    `.vstpreset`）は Suonatore しか知らない。Up が一覧の前へ（`midiInstrument` と同じ）。Suonatore が無ければ状態バーにそう出す。
  - **song に歌とミックス（2026-12-01・オーナー「ミキサーの設定に沿うように鳴らす。既定では singer のパートは声を鳴らす」）**:
    `LinkNote.Sung`（声が歌う音符＝歌うパートの、誰も歌わない節（`SungVoices.Unsung`）でない音符・プレビューと同じ規則）と
    `LinkSong.Mix`（スコアのミックスの線＝`ScorePlayback.MixOf`）。DAW の準備は使わない（DAW のミキサーが主・§10.3 のまま）。Suonatore の
    自前のプレーヤーは、声のトラック `NAME (voice)` を足し、声が届いたら楽器から歌う音符を外し（届くまでは楽器が代わり）、線ごとの音量・
    パン・オンオフとスコアの線で鳴らす。網 `LinkSongTests.TheNotesAVoiceSings_AreMarked_AndTheScoresMixGoesWithTheSong`。
  - **§4.1 プレビューが聞いている音 `heard`（2026-12-02・オーナーの決定「A」）**: オーナーの報告「声のあるパートをミキサーで楽器も
    鳴るようにすると、sound があるのに midiInstrument が鳴ったり、鳴らなかったりする」。Suonatore の自前のプレーヤーは `Mix`（スコアの
    `mix`）だけで鳴らし、プレビューのミキサーで変えたこと（その場のオンオフ・声のパートの楽器・保存していないフェーダー・試している
    `mix`）を知らなかった。**曲（`song`）はスコアが言うことのまま**にして（DAW のミキサーが主＝上の方針と §10.3）、聞き手の状態を別の
    窓口にした: `heard(uri, { score? })` → `{ Lines: [{ Kind: part|voice|score, Name?, On, Gain, Volume(dB|null), Pan }], InstrumentsWithVoices }`
    と `onDidChangeHeard`（ミキサーが変わって 300 ms 落ち着いたら）。**どの score か**は `shownScore(uri)`（プレビューが出している
    score、最初の score は `''`、プレビューが無ければ `undefined`）と `onDidChangeShownScore`（2026-12-02 のオーナーの報告: プレビューを
    `score english` にしても、Suonatore の自前のプレーヤーは score なしで頼んで最初の score の日本語を歌った。Suonatore 依頼 6）。中身はプレビューと書き出しと**同じ規則**で Lily# が計算する
    （`linkHeard.heardOf`: 聞いている `mix` の線＝`lilysharp/mixHeard`・`mix` を聞いていないときはミキサーのフェーダー `mixNow`・
    スイッチは `underMixSwitches`）＝規則を二重に書かない。その score を出しているプレビューが無ければ `undefined`。**使うのは
    ミキサーを持たないプレーヤー（Suonatore の自前）だけ**、DAW は使わない。`DawPlayer.followsPreviewMixer: true` のプレーヤーには、
    プレビューのミキサーの上に「このミキサーが聞こえる音を決める」と出す（DAW のときは今まで通り「DAW のミキサーが決める」）。
    **プレビューが自分で鳴らしていた一部分**（Alt+M の 1 小節・AI の変更の帯の ▶）も、プレーヤーがあればそちらに頼む（`dawPlayStretch`:
    最初の音の小節の頭から最後の音の終わりまで、1 回）＝誰が鳴らしても同じ音。プレーヤーが無いときはサウンドフォントが鳴らし、
    `sound` のあるパートは `midiInstrument` が代わり＝それを状態バーに 1 回言う。Suonatore 側は依頼（Suonatore の `docs/repro/REQUESTS.md` の 1）。
    網 `linkHeard.test.ts`。
  - **▶ がプレーヤーを起こす `setPlayerStarter`（同日・オーナーの報告「歌のパートの楽器を有効にしても VST が鳴らない。ホストが
    開始していないのかも」）**: その通りだった＝Suonatore はホストが起きてからプレーヤーを登録し、ホストを起こすのはコマンドと音色の
    選択だけ。オーナーの選択「起こすのは ▶ と音色の選択」（Suonatore `host-design.md` §4.8）の ▶ が無かった。exports に
    `setPlayerStarter({ name, wants(lys), start(lys) })`: プレビューを描くたびに `wants` を訊き（`tellStartable`→ページの
    `dawStartable`）、プレーヤーが無いのに ▶ が押されたら `start` を頼み（`dawStart`）、プレーヤーが付いたら（`dawPlayer`）その ▶ を
    A から鳴らす。起こせなければ理由を出してページが自分で鳴らす（`dawStartFailed`）。起こすのは 1 回まで（来なかったプレーヤーを毎回
    待たない・プレーヤーが去れば次の ▶ でまた起こす）。Suonatore 側は依頼 3（音色を読み込んでから `setDawPlayer`）。
    **同日のオーナーの決定で 2 つ改めた**: ① 「VST も score に使われていればすぐ起動（マイクがプレビューを開くとすぐ準備するのと
    同じ）」＝プレビューを描いて starter が欲しがれば、そのプレビューで 1 回、すぐ `start`（`tellStartable`→`startPlayer`→ページの
    `dawStarting`）。手で閉じたホストは自分では起こし直さない（▶ かプレビューの開き直しで）。「起こすのは ▶ と音色の選択」を置き換えた。
    ② 「準備ができていない状態で ▶ を押したら、サウンドフォントですぐ鳴らし、準備ができたらすぐ VST に切り替える」＝待たない。
    プレーヤーが付いた瞬間、ページの再生を止め、今の位置（`playbackScoreSeconds`→四分音符）から `dawPlay`（A-B・繰り返しは
    `dawRange` のまま）＝`handOver`。歌声が楽器の代わりから途中で入るのと同じ考え。止めていれば何も渡さない（次の ▶ がプレーヤーの）、
    起こせなければサウンドフォントのまま理由を出す。⚠️ 切り替えの瞬間は、ページを止めてからプレーヤーが鳴り出すまでの隙間がある。
  - **録音のある譜面（2026-12-03・オーナーの決定「Suonatore が録音に合わせて鳴らす」）**: 報告「カブトムシでミキサーの Audio を
    オンにしても鳴らない」＝Suonatore が鳴らしている間、プレビューは自分の音（録音も）を出さず、Suonatore は録音を受け取らず
    譜面のテンポで鳴らしていた（プレビューと書き出しは、録音のある譜面を聞く聞かないにかかわらず録音の小節の上で鳴らす）。
    窓口 `audio(uri, { score? })` → `{ File, On, Gain, Volume, Pan, Bars: [{ Q, T }] }`（`linkAudio.ts`）: `Bars` は譜面の
    小節線の Q と録音の秒（n 番目の小節が n 番目に・最後は両方にある最後の小節の終わり。間は直線、外はその小節の速さ＝`carry`）、
    `File` はプレビューの録音プレーヤーが今の鳴らし方（オクターブ・パートのスイッチと音量と位置）で描いた WAV（自分の速さ・
    `audioRenderOf`、書き出しと同じ道）。描き直すのは `renderKey` が変わったときだけ。録音が聞こえない（オフ・silent）ときも
    `Bars` は返す（スイッチはミュート）、`File` は null。Timing: Score・小節が合わない・録音が無いときは undefined＝譜面のテンポ。
    ページは `practiceState.audio` に `barsQ`（`warpNow` の小節を `qOfSeconds` で Q に）と `renderKey` を足す。変わったことは
    `onDidChangeHeard` で知らせる。歌声は Suonatore が `renderStems` を録音込みで頼めば録音の秒の上で来る。Suonatore 側は依頼 11。
  - **パートごとに準備ができ次第 VST へ（同日・オーナーの決定「① と ② の両方」・伸ばしている音は「鳴らし終えてから渡す」）**:
    Suonatore の問い 7 の答え（`Suonatore/docs/repro/lilysharp-reply-2026-12-02-per-part-switch.md`）を受けて依頼 8。Suonatore は
    `start` の早いうちに `setDawPlayer` し、読み込んでいないパートは自分のサウンドフォントで鳴らし、VST が聞こえない打音に答えた
    パートから差し替える（切り替えの時点で鳴っているノートはサウンドフォントのまま終わりまで、次のノートから VST）＝音を出すのは
    最初から Suonatore だけ、上の隙間も無くなる。Lily# 側: `progress` に `part`・`state`（`loading`・`ready`・`failed`）＝
    `PlayerStartProgress`。ページは `vstPartStates` に持ち、ミキサーの VST の行のランプをそのパートの状態で光らせ、読み込み中は
    行の下の縁に往復する帯（1 つの音色に何 % は無い）。知らせの無いパートは「待ち」でランプを消す（読み込みは 1 つずつ順）。
    ▶ の上のランプは、プレーヤーが付いていても読み込み中のパートがある間は琥珀色。`handOver` は起こせないとき用に残す。
  - **▶ の上に楽器の印とバー（同日・オーナーの決定「上下で分ける」）**: 歌声のマイク（右下）とバー（下の縁）の鏡＝**上は楽器、下は声**。
    右上の印（八分音符・マイクと同じ線の描き方＝オーナーの選択、鍵盤とウクレレを経て。キーの中のランプ）: 消えている＝プレーヤーは寝ている（▶ で起こす）・琥珀色で点滅＝音色を読み込み中・青＝自前のプレーヤーが鳴らしている・
    赤＝起こせなかった（hover に理由）。上の縁のバー: 読み込みの「何個中何個」（`start` の `progress` → `dawStartProgress`。来なければ
    往復する帯）。**0.7 秒で済む起動では何も出さない**（`VST_LOADING_SHOWN_MS`）。出すのは `sound` のある score だけ（starter が
    欲しがる・自前のプレーヤーが付いている）＝DAW のトラックが鳴らすときは出さない。印のクリックは ▶。進み具合は依頼 4。
  - 網: `StepRequestTests.ASound_IsSteppedBySuonatore_TheStepSaysWhereAndWhat`・`MidiInstrumentTests.ASound_IsOneQuotedPluginAndSound`・
    `LinkSongTests.APartsSound_GoesWithIt`。
  - **試聴もパートの音源で（2026-12-02・オーナー「音符をクリックすると鳴るけど、sound 行があれば VST で鳴らせるか」）**: `lilysharp/auditionAt`
    の答えに音のパート（export の、無ければ音楽を持つパート）と `sound`（`NoteStepper.Audition.Part`／`Sound`）。拡張の exports の
    `setAuditioner`（`Auditioner`: `has(lys)`・`audition(lys, part, sound, notes)`＝その場で答える）に、試聴の 3 つの入口（カーソル・打ち込み・
    送りキー）が先に訊き、`false` ならサウンドフォント。音は `auditionCore.auditionNotes`（和音・ポロロン・1 本ずつ）。**Suonatore のホストが
    その `.lys` で起きているときだけ**（オーナーの選択: 試聴でホストは起こさない）。Suonatore 側は `host-design.md` §4.8。網
    `StepRequestTests.TheAudition_NamesThePartAndItsVst3Sound`・`auditionCore.test.ts`。
  - **カーソルが `midiInstrument` と `sound` に乗ると、その音を鳴らす（同日・オーナーの依頼）**: 前は変えたときだけ（`SOUNDS_WHEN_CHANGED`）。
    今はカーソルでも鳴る（`SILENT_ON_CARET` に残るのは `tuning` と `instrument` だけ）。`sound` の上は `auditionAt` が Kind `sound`・パート・
    音色だけを返し（音の高さなし・`NoteStepper.SoundAudition`）、拡張は Suonatore の `hearSound`（音色に合う試し弾き）に頼む。**鳴らせなければ
    黙る**（オーナー、同日:「ホストが起きていないときに midiInstrument の音が鳴るのは不自然」→ 選択「鳴らさない」）。記憶は位置だけで
    （`AuditionMemory.caretLandedOnSound`）。網 `TheAudition_OnASound_IsThatSound_AndNothingInItsPlace`。

## 5. Link 拡張とプラグインの通信

- **ローカルだけ**（127.0.0.1 の TCP、または名前つきパイプ）。VS Code の窓ごとに Link 拡張が 1 つのサーバーを開き、
  **見つけ方のファイル**（ユーザーのフォルダの `LilySharp/link/*.json`: ポート・合言葉・開いている文書）を書く。プラグインはそれを読んで、
  自分の文書を開いている VS Code につなぐ。合言葉はそのファイルにだけある（同じ PC の他のユーザーからはつなげない）。
- メッセージ（JSON・長さ前置き）:
  - プラグイン → 拡張: `hello`（文書・score・パート・プラグインの版）／`transport`（再生中か・PPQ・DAW のテンポと拍子・30 回/秒まで）
  - 拡張 → プラグイン: `notes`（写し・版）／`tempo`（Lily# の地図の指紋と要点）／`status`（「VS Code で文書が開いていない」など）
- VS Code が閉じている・文書が開いていない: プラグインは最後の写しで鳴らし続け、画面に「Lily# とつながっていない」と出す。
  写しはプラグインの状態として DAW のプロジェクトにも保存する＝VS Code 無しでも開き直した DAW は鳴る（編集は反映されない）。

## 6. 楽譜が付いて来る（DAW の位置で光る）

- プラグインの `transport` を Link 拡張が受け、Lily# の `follow(uri, score, q)` に渡す。Lily# は四分音符→プレビューの時間に直し（自分の
  テンポの地図）、今の「鳴っている所を光らせる」をその時間で動かす（プレビューの MIDI 出力が壁時計で光らせるのと同じ形）。
- 複数のプラグインが同時に送ってくる: 拡張は 1 つ（最初につないだもの）だけを使う。

## 7. テンポの照合と直し方

- プラグインは再生中、DAW が渡すテンポと拍子（`ProcessContext.tempo`・`timeSigNumerator`）を、Lily# の地図のその PPQ のものと比べる。
  違えば拡張に知らせ、VS Code のステータスバーと プラグインの画面に「DAW のテンポが楽譜と違う（○小節目から）」。
- **REAPER**: 拡張が `ReaperTempoScript`（`daw-tempo-map-design.md` §7）を書いて、動いている REAPER に渡す（`reaper.exe -nonewinst`）＝ワンクリックで直る。
  .lys のテンポを変えたときも、利用者の設定で自動にできる。
- **Cubase**: 自動で書く道が無い（スクリプト無し）。テンポの地図の `.mid`・DAWproject・Cubase のテンポの取り込みのどれが確実かを
  Cubase の実機で比べてから決める（`mix-engine-design.md` §0 の調査: DAWproject のテンポは不安定という報告）。

## 8. DAW の準備

- **REAPER**: 拡張が ReaScript を書いて渡す。パートごとにトラックを作り、Link を挿し（状態＝文書・score・パート）、既定の音源（ReaSynth か、
  利用者が選んだもの）を後ろに挿し、Link の MIDI がその音源に届く配線にする。テンポの地図とマーカーも同じスクリプトで。
- **Cubase**: 拡張が DAWproject を書く（トラック・Link のプラグインとその状態・マーカー・テンポ）。Cubase Pro／Artist 14.0.20 から。
  Link の MIDI を音源へ渡す経路（VST3 の楽器の MIDI 出力を別のトラックの入力にする＝Cubase は可能という報告が多い・プラグインによっては
  鳴らない例がある・LE は不可）は実機で最初に確かめる。だめなら Link 自身が音源を挿す形（Link がホストになる）は**採らない**
  （ホストを作らない決定）＝仮想 MIDI ポートを予備にする。
- パートを足した・消した: 拡張が知らせ、REAPER は準備のスクリプトでトラックを足す／消すか訊く。

## 9. 段取り

| 段 | 中身 | 確かめ |
|---|---|---|
| L0 ✅ | Lily# 本体: §4 の API（言語サーバーの要求・拡張の exports）と網（2026-11-29） | 網・Lily# の `.mid` と同じ音符か・実物の VS Code |
| L1 ✅ | Link 拡張の骨組み: §5 のサーバー・見つけ方のファイル・試験用のクライアント（プラグインの代わり）で写しと位置が往復する（2026-11-29・repo Suonatore の `docs/DESIGN.md` §2・§3.1） | 試験用クライアントで・実物の VS Code |
| L2 ✅ | Link プラグイン（VST3・Windows）: つなぐ・写しを受ける・PPQ で MIDI を出す（2026-11-29・Suonatore の `docs/DESIGN.md` §3.3） | REAPER: 書き出した音の高さが楽譜どおり・VS Code で直した音が次の書き出しに入る・VS Code 無しでも保存した写しで鳴る |
| L3 ✅ | REAPER の準備のスクリプト・楽譜が付いて来る（§6）・テンポの照合（§7）（2026-11-29・下の「L3 で実装した形」） | REAPER（Lab `sessions/p1426/suonatore-setup`・`suonatore-follow`） |
| L4 | Cubase の体験版で: MIDI の経路・DAWproject・テンポ | Cubase Pro |
| L5 | 歌声の音声・アーティキュレーション→キースイッチ・強弱の CC（Lily# 側の仕事・`mix-engine-design.md` §0） | — |

- L0 は Lily# 本体だけで閉じる＝訊かずに着手できる大きさ。L1 から別の repo。
- **L3 で実装した形（2026-11-29）**:
  - Lily# 本体: exports の `follow(uri, { playing, q, bpm } | null)`（`linkVersion` は 1 のまま・足しただけ。Suonatore は有無を見る）→
    その `.lys` のプレビューに `dawPosition`。プレビュー（`previewHtml.ts` の `dawPosition`・`dawFollowStart`・`dawFollowEnd`）は再生の
    リストを訊き（音は出さない）、DAW の四分音符を拍の位置（`PlaybackBeat.Q`・`secondsOfQ`）で楽譜の秒に直した時計で、いつもの
    「鳴っている所を光らせる」（`followAlong`）を回す。メッセージの間は DAW のテンポで進める・0.5 拍より飛んだら（ループ・シーク）探し直す・
    1.5 秒何も来なければやめる・プレビュー自身の ▶ が優先・追従中に直した楽譜は新しい音符で続ける。網（`secondsOfQ`・exports）。
  - **オーナーの報告（同日）「REAPER から再生すると、光る音符が飛ばされる」**への直し 2 つ: (1) DAW が前面で VS Code が裏のあいだ、ブラウザーは
    ページのタイマーを約 1 秒に 1 回へ間引く＝追従中も拡張に「再生中」（`playState`）と言い、拡張の 50 ms の合図（followTicker）で光らせる。
    (2) DAW は聞こえる音より先に、まとまって計算する（REAPER の先読み）＝届く位置が先へ飛んでは止まる。届いた位置に飛びつくと、その間の
    音符を飛ばす＝時計は今の所から続け、速さを最大 ±25% 変えて 0.5 秒で追いつく（`dawRetime`・戻らない・飛ばない）。1 拍より大きい差だけ
    頭出し・ループとしてすぐ合わせる。Claude の環境では症状が出なかった（VS Code の窓が見えたまま・届く位置の揺れは ±0.035 拍）＝
    オーナーの環境での確かめを待つ。測り方は Lab `sessions/p1426/suonatore-follow`（`told.json`・`lit.json`・合図の数・最長の間隔）。
  - Suonatore: コマンド「Set Up REAPER for This Score」（パートごとのトラック・Suonatore に `.lys`／score／パートを状態で書く・音源・
    score に無いパートはミュート・テンポの地図・マーカー・1 回の取り消し・2 回目は作ったトラックを残す）。テンポの照合はプラグインでなく
    拡張で（プラグインの transport と楽譜の地図を比べ、違えばステータスバーに小節つきで・押すと準備をやり直す）。詳細は Suonatore の `docs/DESIGN.md` §3.4。

## 10. オーナーの答え（2026-11-29）

1. **repo は当面 private**。名前は「DAW との連携と分かる（DAW は副題でもよい）・Cantoria／Calamo／Orecchiante と統一感・製品の方針を表す」もの
   ＝**未決**。Claude の案: **Leggio**（譜面台＝DAW の楽器が Lily# の楽譜を譜面台に立てて演奏する・推し）／Concertante（協奏して）／
   Partitura（総譜）。副題「— Lily# for your DAW」。調べた結果（2026-11-29・ウェブ検索・商標の登録簿は未確認）: Leggio は同じ分野に同名あり（Linux の
   譜面台アプリ Leggio・iOS の Smartleggio）＝外す。Partitura は「楽譜」の一般語で、Python の楽譜処理ライブラリ partitura もある＝外す。
   Concertante は同名の音楽ソフトが見つからない（近いのは Concertino・Concerto Pro）＝**推しを Concertante に変更**。Ripieno（合奏の総奏部）も同名なし。
   ⇒ **決定（オーナー、同日）: 名前は Suonatore（スオナトーレ＝奏者）・アイコンはセーニョ（`scripts.segno`・すみれ色 295 `#b7a0fb`）**。
   経緯: 記号から選び直してセーニョ＋「Dal Segno」が出たが、一族の名前は人・場所・道具・動きで記号の名前ではない（オーナー）＝名前は役、記号は
   別の層の意味（記号＝楽譜を読んで弾く奏者）。Concertante は検索のノイズが多い（オーナー）。Suonatore も同名の音楽ソフトはウェブ検索で見つからない
   （商標は未確認）。各トラックのプラグインが自分のパートを読んで弾く姿＝名前どおり。repo `Suonatore`（private）・拡張 `yotsuda.suonatore`・
   副題「Suonatore — Lily# for your DAW」。（この文書の「Link」は Suonatore のこと。）（この文書の「Link」は仮の呼び名。）
2. **C++ の開発環境を入れてよい**（Visual Studio の C++ と CMake・L2 から）。
3. **DAW のミキサーが主・`mix { }` と練習のフェーダーは Link に渡さない**。⇒ オーナーの問い「score の定義に関係なく全パートが送られるのか」
   への答え: **いいえ**。渡さないのは聴き方（音量・パン・ミュート・`mix` の `on`／`off`）だけ。どのパートを送るか・構成（セクションの順と反復＝
   DAW のタイムライン）は選んだ score が決める。~~score に無いパートは、DAW の準備のときに「score に無いパートも送る」を選べる~~
   ⇒ **オーナーの決定（同日）: 全パートを送り、DAW の側でオンオフする。既定のミュートは score のとおり**＝score に無いパートは既定でミュート
   （score の `mix` が `on` にしたものは鳴る）、`mix` で `off` のパートもミュート。プレビューが既定で鳴らすものと同じ。`LinkPart.Muted`。
4. **大きさによる＝小さいなら写しで鳴る方が便利**。見積もり: 音符 1 つ約 20 バイト・1 パート数千音で 20〜100 KB・8 パートで数百 KB（圧縮で約半分）
   ＝DAW のプロジェクトの普通の大きさ（数 MB）に比べて小さい ⇒ **写しを DAW のプロジェクトに保存する**。L2 で実測する。
