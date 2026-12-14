using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace VatSysExtensions.Analyzers;

/// <summary>
/// VSE0001: Warns when a class implements <c>vatsys.Plugin.IPlugin</c>. vatSys loads these classes only at startup, and
/// cannot unload them. An extension (<c>IExtension</c>) can start and stop while vatSys runs.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PluginInterfaceAnalyzer : DiagnosticAnalyzer
{
    public const string DiagnosticId = "VSE0001";

    const string PluginInterfaceName = "vatsys.Plugin.IPlugin";

    static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        title: "Implement IExtension, and not IPlugin",
        messageFormat: "The class {0} implements IPlugin. vatSys loads IPlugin classes only at startup, and cannot unload them. Implement IExtension, so that the vatSys Extension Host can start and stop the class while vatSys runs.",
        category: "Design",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(compilationContext =>
        {
            // A project that does not reference vatSys cannot implement IPlugin
            var pluginInterface = compilationContext.Compilation.GetTypeByMetadataName(PluginInterfaceName);
            if (pluginInterface is null)
                return;

            compilationContext.RegisterSymbolAction(
                symbolContext => AnalyzeType(symbolContext, pluginInterface),
                SymbolKind.NamedType);
        });
    }

    static void AnalyzeType(SymbolAnalysisContext context, INamedTypeSymbol pluginInterface)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Class)
            return;

        // Only the class that declares the interface gets the warning, and not the classes that inherit from it
        if (!type.Interfaces.Contains(pluginInterface, SymbolEqualityComparer.Default))
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, type.Locations[0], type.Name));
    }
}
