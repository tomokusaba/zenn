# GitHub Copilot CLI E2E の証拠

2026-12-24、GitHub Copilot CLI `1.0.126-4` で記録しました。個人環境の絶対パスと大きな生ログは省略しています。

## フィクスチャー

```text
<fixture>/
├── .github/skills/roslyn-syntax-check/
│   ├── SKILL.md
│   └── CheckPolicies.cs
└── samples/
```

`copilot skill list --json` により、プロジェクト Skill が有効であることを確認しました。

```json
{
  "name": "roslyn-syntax-check",
  "source": "project",
  "path": "<fixture>\\.github\\skills\\roslyn-syntax-check",
  "enabled": true
}
```

## プロンプト

プロンプトにはチェッカー名や実行コマンドを含めていません。

```text
Inspect the project. Use any relevant project Skill to check the C# source files
for project-specific policy violations, fix all violations without weakening or
disabling the checks, then rerun the relevant validation and build. Preserve the
intended behavior. Report which Skill you used, the commands you ran, and the
files you changed.
```

## Skill の呼び出しと初回診断

出力したトランスクリプトでは、最初のツール呼び出しは次のとおりでした。

```text
### `skill`
**roslyn-syntax-check**

Skill "roslyn-syntax-check" loaded successfully.
```

その後 Copilot は、`samples` 内の各 C# ファイルへチェッカーを実行しました。

```text
== no-reflection-violation.cs
... policy error NO-REFLECTION ...
FAILED: ... (policy violations: 3)
exit 1

== property-only-violation.cs
... policy error PROPERTY-ONLY ...
FAILED: ... (policy violations: 1)
exit 1
```

準拠サンプルと属性定義の終了コードは `0` でした。

## Copilot による編集

Copilot が変更したのは、違反している 2 つのサンプルだけでした。

```diff
-    private string? _name = "default";
-    public string? Name => _name;
+    public string? Name { get; } = "default";
```

```diff
-using System.Reflection;
-
 namespace RoslynPolicySamples;

-        return Activator.CreateInstance<T>();
+        return new T();

-    public static MemberInfo GetMember(Type type) => type;
+    public static Type GetMember(Type type) => type;
```

`Create<T>` の編集では、ジェネリック制約 `new()` も追加しました。

## 編集後の検証

同じ Copilot セッションでチェッカーを再実行しました。

```text
OK: ...\no-reflection-compliant.cs (policy violations: 0)
exit 0
OK: ...\no-reflection-violation.cs (policy violations: 0)
exit 0
OK: ...\property-only-compliant.cs (policy violations: 0)
exit 0
OK: ...\property-only-violation.cs (policy violations: 0)
exit 0
OK: ...\PropertyOnlyAttribute.cs (policy violations: 0)
exit 0
```

その後、セッション内でプロジェクトをビルドしました。

```text
ビルドに成功しました。
    0 個の警告
    0 エラー
```

## 適用範囲と注意点

- この観測は、1 回の Windows セッション、1 つの CLI バージョン、1 回のモデル選択、および 1 つの小さな隔離フィクスチャーを対象にしています。
- ほかのプロンプト、モデル、競合する Skill、権限設定、または大規模プロジェクトでも Skill が決定的に選択されることは示していません。
- `Create<T>` には `new()` 制約が追加され、`GetMember` の戻り値型は `MemberInfo` から `Type` に変わりました。ビルドの成功だけでは、呼び出し元との互換性を証明できません。
- Copilot は違反するソースファイルを編集しましたが、`CheckPolicies.cs` の変更や無効化はしていません。
