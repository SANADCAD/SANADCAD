# Security Policy — SANAD CAD

## Reporting a Vulnerability
Please **do not** open a public GitHub issue for security vulnerabilities. Report them privately via **[GitHub Security Advisories](https://github.com/SANADCAD/SANADCAD/security/advisories/new)** or email **`sanadcad@gmail.com`**.

## Built-In Security Controls
- **Path Traversal Protection:** `SecurityAndStability.SanitizeSafePath` blocks `..` escapes and untrusted roots on `XREF` and AI Bridge file operations.
- **XXE Protection:** XML readers use `DtdProcessing.Prohibit` and `XmlResolver = null` (`SecurityAndStability.CreateSafeXmlSettings`).
- **Atomic File Writes:** Project saves and session files write to temporary files and replace atomically (`SecurityAndStability.AtomicWriteText`).
- **Geometry Sanitization:** `SecurityAndStability.SanitizeModelGeometry` repairs `NaN`/`Infinity` coordinates before rendering or saving.
- **Local AI Bridge (`127.0.0.1:18765`):** Bound strictly to loopback (`127.0.0.1`), with optional `CADSKETCH_API_TOKEN` header validation (`X-CadSketch-Token`).

## Pre-Release Secret Hygiene
Before making any fork or repository public:
- Verify no API tokens, SSH keys, or VPS credentials exist in code or commit history.
- If any secret was ever committed locally, revoke/rotate it immediately and rewrite history before pushing.
