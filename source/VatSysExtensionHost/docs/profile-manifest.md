# Profile manifest

This guide is for profile maintainers.
It details how to control the extensions that the users of a profile can run.

A profile can contain an `extensions.json` file in its root directory.
It tells the extension host which extensions the profile needs, allows, and does not allow:

```json
{
  "schemaVersion": "1.0.0",
  "allowUnlisted": true,
  "extensions": {
    "dev.eoinmotherway.tag-list": {
      "policy": "required",
      "version": "[1.2.0, 2.0.0)"
    },
    "dev.example.old-menus": {
      "policy": "disallowed",
      "reason": "It conflicts with Eurocat Menus."
    }
  }
}
```

| Property | Description |
|---|---|
| `schemaVersion` | The version of the manifest format, as a SemVer 2.0 version. The extension host reads the versions `1.x.x`. Use `1.0.0`. |
| `allowUnlisted` | If `false`, the profile allows only the extensions that it lists. The default is `true`. |
| `extensions` | The rules for each extension. The key is the ID of the extension. |
| `extensions.*.policy` | `required`, `optional` (the default), or `disallowed`. If no allowed version of a required extension is installed, the extension host shows an error in the vatSys error window. The extension host does not start a disallowed extension. |
| `extensions.*.version` | The versions that the profile allows, as a NuGet version range (for example, `[1.2.0, 2.0.0)`). The extension host enables the latest installed version in the range. The other versions cannot start. |
| `extensions.*.reason` | Why the profile does not allow the extension. The Extension Manager shows it. |
| `source` | An HTTPS URL. The extension host downloads the manifest from it, and uses it in place of the local manifest. |

## Remote manifest

To change the rules without a profile update, put the manifest on a web server, and put only the source in the profile:

```json
{
  "schemaVersion": "1.0.0",
  "source": "https://example.com/vatsys/extensions.json"
}
```

The extension host downloads the manifest each time vatSys starts, and keeps a copy in `%LOCALAPPDATA%\VatSysExtensions\ProfileManifests`.
If the download fails, or if the downloaded manifest is not valid, the extension host uses the copy.
A remote manifest cannot have a `source`.
