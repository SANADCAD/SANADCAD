# Plugin & Extension Development Guide — SANAD CAD

SANAD CAD provides a managed plugin system in `PluginSystem.cs` so developers can add custom tools, commands, generators, and exporters without modifying the core executable.

## Architecture Overview
- **Core Host:** `PluginSystem.cs` loads compiled `.dll` plugins from the application's `plugins/` directory (resolved safely via `AppContext.BaseDirectory`).
- **Safety & Isolation:** Plugins must respect `SecurityAndStability.cs` rules (no unsafe path traversal, no unvalidated external network calls, no `NaN`/`Infinity` geometry).
- **License Compatibility:** Distributed plugins interacting closely with SANAD CAD must be compatible with **GNU AGPL-3.0** (see `LICENSE` and `THIRD_PARTY_NOTICES.md`).

## Creating a Plugin
1. Create a `.NET 8` (`net8.0-windows`) Class Library referencing `SANADCAD.dll`.
2. Implement the plugin entry interface defined in `PluginSystem.cs`.
3. Register custom commands, geometry builders, or export helpers cleanly.
4. Test locally by placing the built `.dll` in `plugins/` next to `SANADCAD.exe` and running `.\verify.ps1`.

## Submitting a Community Extension
- Fork `SANADCAD/SANADCAD`, include source code + unit tests + `README` for your plugin, and open a Pull Request or share it in [GitHub Discussions](https://github.com/SANADCAD/SANADCAD/discussions).

---

## دليل تطوير الإضافات والامتدادات (العربية)
- يتيح ملف `PluginSystem.cs` بناء إضافات `.NET 8` (`.dll`) تُوضع في مجلد `plugins/` بجانب `SANADCAD.exe`.
- يجب أن تلتزم كل إضافة بقواعد الأمان في `SecurityAndStability.cs` وأن تجتاز الاختبارات قبل الدمج، مع التوافق مع ترخيص **AGPL-3.0**.
