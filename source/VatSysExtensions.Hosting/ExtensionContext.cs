namespace VatSysExtensions.Hosting;

/// <summary>
/// Information about the extension. Get it from the service provider.
/// </summary>
/// <remarks>
/// The extension host loads the assembly from bytes. Thus, <c>Assembly.Location</c> is empty. Use
/// <see cref="AssemblyPath"/> to find the files beside the assembly.
/// </remarks>
/// <param name="Id">The ID from the <c>extension.json</c> file of the extension.</param>
/// <param name="AssemblyPath">The full path of the file that the extension host loaded the assembly from.</param>
public record ExtensionContext(string Id, string AssemblyPath);
