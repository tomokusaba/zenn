#:package Microsoft.CodeAnalysis.CSharp@5.9.0

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: dotnet run --file CheckPolicies.cs -- <path-to-source.cs>");
    return 2;
}

var displayPath = args[0];
var fullPath = Path.GetFullPath(displayPath);

if (!File.Exists(fullPath))
{
    Console.Error.WriteLine($"Input file not found: {displayPath}");
    return 2;
}

string source;

try
{
    source = await File.ReadAllTextAsync(fullPath);
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Could not read {displayPath}: {exception.Message}");
    return 2;
}

var parseOptions = new CSharpParseOptions(
    LanguageVersion.Preview,
    DocumentationMode.Parse,
    SourceCodeKind.Regular);
var root = CSharpSyntaxTree.ParseText(source, parseOptions, fullPath).GetRoot();
var violations = new List<(string RuleId, int Position, int Line, int Column, string Message)>();

foreach (var @class in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
{
    var hasPropertyOnlyAttribute = @class.AttributeLists
        .SelectMany(static list => list.Attributes)
        .Any(static attribute =>
        {
            var finalName = attribute.Name.ToString().Split('.').Last();
            return finalName is "PropertyOnly" or "PropertyOnlyAttribute";
        });

    if (!hasPropertyOnlyAttribute)
    {
        continue;
    }

    foreach (var member in @class.Members.Where(static member => member is not PropertyDeclarationSyntax))
    {
        var memberName = member switch
        {
            FieldDeclarationSyntax field => field.Declaration.Variables.FirstOrDefault()?.Identifier.ValueText ?? "(field)",
            MethodDeclarationSyntax method => method.Identifier.ValueText,
            ConstructorDeclarationSyntax constructor => constructor.Identifier.ValueText,
            BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
            _ => member.Kind().ToString(),
        };
        var start = member.GetLocation().GetLineSpan().StartLinePosition;
        violations.Add((
            "PROPERTY-ONLY",
            member.SpanStart,
            start.Line + 1,
            start.Character + 1,
            $"[PropertyOnly] class {@class.Identifier.ValueText} may contain only properties; member '{memberName}' is not allowed."));
    }
}

foreach (var directive in root.DescendantNodes().OfType<UsingDirectiveSyntax>())
{
    var importedName = directive.NamespaceOrType?.ToString() ?? directive.Alias?.Name.Identifier.ValueText ?? string.Empty;
    if (importedName is "System.Reflection" ||
        importedName.StartsWith("System.Reflection.", StringComparison.Ordinal) ||
        importedName is "global::System.Reflection" ||
        importedName.StartsWith("global::System.Reflection.", StringComparison.Ordinal))
    {
        var start = directive.GetLocation().GetLineSpan().StartLinePosition;
        violations.Add((
            "NO-REFLECTION",
            directive.SpanStart,
            start.Line + 1,
            start.Character + 1,
            "NoReflectionSyntaxPolicy: importing the System.Reflection namespace is not allowed."));
    }
}

foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
{
    var isActivator = IsNamedMemberInvocation(invocation.Expression, "Activator", "CreateInstance");
    var isTypeGetType = IsNamedMemberInvocation(invocation.Expression, "Type", "GetType");

    if (!isActivator && !isTypeGetType)
    {
        continue;
    }

    var start = invocation.GetLocation().GetLineSpan().StartLinePosition;
    violations.Add((
        "NO-REFLECTION",
        invocation.SpanStart,
        start.Line + 1,
        start.Character + 1,
        isActivator
            ? "NoReflectionSyntaxPolicy: Activator.CreateInstance is not allowed."
            : "NoReflectionSyntaxPolicy: Type.GetType is not allowed."));
}

foreach (var identifier in root.DescendantNodes().OfType<IdentifierNameSyntax>()
         .Where(static identifier => identifier.Identifier.ValueText == "MemberInfo"))
{
    var start = identifier.GetLocation().GetLineSpan().StartLinePosition;
    violations.Add((
        "NO-REFLECTION",
        identifier.SpanStart,
        start.Line + 1,
        start.Character + 1,
        "NoReflectionSyntaxPolicy: the MemberInfo type name is not allowed."));
}

var orderedViolations = violations
    .OrderBy(static violation => violation.Position)
    .ThenBy(static violation => violation.RuleId, StringComparer.Ordinal)
    .ToArray();

if (orderedViolations.Length == 0)
{
    Console.WriteLine($"OK: {displayPath} (policy violations: 0)");
    return 0;
}

foreach (var violation in orderedViolations)
{
    Console.WriteLine(
        $"{displayPath}({violation.Line},{violation.Column}): policy error {violation.RuleId}: {violation.Message}");
}

Console.WriteLine($"FAILED: {displayPath} (policy violations: {orderedViolations.Length})");
return 1;

static bool IsNamedMemberInvocation(
    ExpressionSyntax expression,
    string typeName,
    string memberName)
{
    if (expression is not MemberAccessExpressionSyntax memberAccess ||
        GetSimpleName(memberAccess.Name) != memberName)
    {
        return false;
    }

    return GetRightmostSimpleName(memberAccess.Expression) == typeName;
}

static string? GetRightmostSimpleName(ExpressionSyntax expression) =>
    expression switch
    {
        SimpleNameSyntax simpleName => simpleName.Identifier.ValueText,
        MemberAccessExpressionSyntax memberAccess => GetSimpleName(memberAccess.Name),
        _ => null,
    };

static string GetSimpleName(SimpleNameSyntax name) => name.Identifier.ValueText;
