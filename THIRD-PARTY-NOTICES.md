# 第三者ライセンスと帰属表示

Windows x64向け通常配布ZIPに含まれるNuGet依存ライブラリです。各ライブラリには上流のライセンスが適用されます。

| ライブラリ | 配布版 | ライセンス | 対応するソース |
| --- | --- | --- | --- |
| ModelContextProtocol.Core | 2.2.0 | Apache-2.0。上流のLICENSEに記載された一部の既存コードはMIT | [modelcontextprotocol/csharp-sdk](https://github.com/modelcontextprotocol/csharp-sdk/tree/6fa3825973949a9c4f0cd8af344e15a8db09dc35) |
| Microsoft.Extensions.AI.Abstractions | 10.8.3 | MIT | [dotnet/extensions](https://github.com/dotnet/extensions/tree/ccb356f31db9d894807c4fd0c97c2f41553d1524) |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.10 | MIT | [dotnet/dotnet](https://github.com/dotnet/dotnet/tree/f7d90799ce4ef09a0bb257852a57248d2a8fb8dd/src/runtime) |
| Microsoft.Extensions.Logging.Abstractions | 10.0.10 | MIT | [dotnet/dotnet](https://github.com/dotnet/dotnet/tree/f7d90799ce4ef09a0bb257852a57248d2a8fb8dd/src/runtime) |

- [ModelContextProtocol.Core-LICENSE.txt](licenses/ModelContextProtocol.Core-LICENSE.txt) は上流のライセンス移行に関する記載とApache-2.0・MITの本文を収録しています。
- [Microsoft.Extensions.AI.Abstractions-LICENSE.txt](licenses/Microsoft.Extensions.AI.Abstractions-LICENSE.txt) はMicrosoft.Extensions.AI.Abstractionsのライセンスと著作権表示です。
- [Microsoft.Extensions.Runtime-LICENSE.txt](licenses/Microsoft.Extensions.Runtime-LICENSE.txt) と [Microsoft.Extensions.Runtime-THIRD-PARTY-NOTICES.txt](licenses/Microsoft.Extensions.Runtime-THIRD-PARTY-NOTICES.txt) はMicrosoft.Extensions.DependencyInjection.AbstractionsとMicrosoft.Extensions.Logging.Abstractionsのライセンス、著作権表示、両NuGetパッケージに共通の帰属表示です。

MITとApache-2.0は、元のライセンス・著作権・帰属表示を保持したうえで、GPLv3のプログラムと組み合わせて配布できます。[FSFのライセンス互換性一覧](https://www.gnu.org/licenses/license-list.html#GPLCompatibleLicenses)を参照してください。通常配布ZIPはフレームワーク依存型で、Windows Desktop Runtimeは別途インストールが必要です。
