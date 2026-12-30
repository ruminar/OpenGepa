# OpenGepa サウンド設定プリセット

Windows主要操作の［メディア コントロール］→［音量］で、［ミュート切替］の直後に次の2項目をこの順で表示する。

| Preset ID | 表示名 | Windows設定URI | 起動記録 | MCPからの実行 |
| --- | --- | --- | --- | --- |
| `volume-mixer` | 音量ミキサー | `ms-settings:apps-volume` | 記録する | 禁止 |
| `sound-settings` | サウンド設定 | `ms-settings:sound` | 記録する | 禁止 |

- 既存のWindows設定プリセットと同様に、通常権限で指定の設定画面を開く。音声出力先などの選択はWindows設定画面で行う。
- 既存データでも初期表示し、［設定］→［Windows機能］で個別に表示・非表示を切り替えられる。
- 表示名は日本語・英語・中国語（簡体字）で提供し、Windows設定のアイコンを使う。

URIの出典は [Microsoft Learn の Windows 設定一覧](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings#sound)。
