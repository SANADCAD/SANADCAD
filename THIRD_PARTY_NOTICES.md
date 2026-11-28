# Third-Party Notices & License Compatibility — SANAD CAD

SANAD CAD is prepared for release under the proposed **GNU Affero General Public License v3.0 (AGPL-3.0)** (pending final approval by the project owner). Below is the audit of all bundled assets, schemas, and runtime dependencies.

| Component | Source / Author | License | Bundled? | AGPL-3.0 Compatibility |
|---|---|---|---|---|
| **.NET 8 Desktop Runtime / SDK** | Microsoft | MIT License | Self-contained publish output only | Compatible |
| **Poly Haven 1K PBR Maps & HDRIs** (`assets/*.jpg`, `*.png`, `*.ibl.gz`) | Poly Haven | CC0 1.0 Universal (Public Domain) | Yes | Compatible |
| **Direct3D 11 / 12 / DXGI / D3DCompiler** | Microsoft Windows OS | Windows System Libraries | No (OS runtime) | Compatible (System Library Exception) |
| **COLLADA 1.4.1 & 3MF Core XSD Schemas** (`validation/*.xsd`) | Khronos Group / 3MF Consortium | Permissive / Specification validation schemas | Yes (validation only) | Compatible |
| **Open CASCADE Technology (OCCT)** | Open Cascade SAS | LGPL-2.1 with OCCT Exception | **No** (Runtime optional probe only) | Compatible when dynamically linked (`TKernel.dll`) |
| **ODA File Converter** | Open Design Alliance | Proprietary | **No** (External optional CLI probe only) | Not bundled; user-supplied external tool |

## Notes
- No proprietary SDK binaries (`ODAFileConverter.exe`, `TKernel.dll`, `IfcOpenShell`) are redistributed in this repository.
- Native `.cadsketch` project files remain 100% backward-compatible across versions `1` through `5`.
