namespace VatSysExtensions.Hosting;

/// <summary>
/// Tells the vatSys Extension Host to load this class. The class must implement <see cref="IExtension"/>, and it must
/// have a public constructor that has no parameters.
/// </summary>
/// <remarks>
/// The extension host finds this attribute by its full name, and reads the ID from the constructor argument and the other
/// values from the named arguments. Do not change the full name of this attribute, the parameters of its constructor,
/// or the names of its properties.
/// </remarks>
/// <param name="id">
/// Identifies the extension. Use a reverse DNS name (for example, <c>dev.example.my-extension</c>). The extension host can load
/// many builds of an extension with the same ID, but only one of them can run at a time.
/// </param>
// TODO: Replace the named arguments with an extension manifest. The format of the manifest is not decided yet.
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ExtensionAttribute(string id) : Attribute
{
    /// <summary>
    /// Identifies the extension.
    /// </summary>
    public string Id { get; } = id;

    /// <summary>
    /// The name that the Extension Manager shows. If <c>null</c>, the Extension Manager shows the ID.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// The person or the organisation that makes the extension, or <c>null</c> if it is not known.
    /// </summary>
    public string? Developer { get; set; }
}
