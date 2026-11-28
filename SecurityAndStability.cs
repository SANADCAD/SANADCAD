using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Media.Media3D;
using System.Xml;
using System.Xml.Schema;

namespace CadSketch {
// Item 20: Security, Path-Traversal Prevention, XXE Protection, Atomic File Saves & Geometry Sanitization
public static class SecurityAndStability {
 public static string SanitizeSafePath(string baseDirectory, string untrustedPath) {
  if (string.IsNullOrWhiteSpace(untrustedPath)) throw new ArgumentException("File path cannot be empty.");
  string trimmed = untrustedPath.Trim();
  if (trimmed.StartsWith("\\\\?\\", StringComparison.Ordinal) || trimmed.StartsWith("\\\\.\\", StringComparison.Ordinal)) {
   throw new UnauthorizedAccessException("Device namespace paths are not permitted.");
  }
  if (string.IsNullOrWhiteSpace(baseDirectory)) {
   return Path.GetFullPath(trimmed);
  }
  string baseFull = Path.GetFullPath(baseDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
  string combined = Path.IsPathRooted(trimmed) ? Path.GetFullPath(trimmed) : Path.GetFullPath(Path.Combine(baseFull, trimmed));
  if (!combined.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase)) {
   throw new UnauthorizedAccessException("Blocked path traversal outside workspace root: " + untrustedPath);
  }
  return combined;
 }

 public static XmlReaderSettings CreateSafeXmlSettings(XmlSchemaSet schemas = null) {
  XmlReaderSettings settings = new XmlReaderSettings {
   DtdProcessing = DtdProcessing.Prohibit,
   XmlResolver = null,
   MaxCharactersFromEntities = 1024,
   MaxCharactersInDocument = 64 * 1024 * 1024
  };
  if (schemas != null) {
   settings.ValidationType = ValidationType.Schema;
   settings.Schemas = schemas;
  }
  return settings;
 }

 public static void AtomicWriteText(string path, string content, Encoding encoding = null) {
  if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Invalid output path.");
  string full = Path.GetFullPath(path);
  string dir = Path.GetDirectoryName(full);
  if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
  string tmp = full + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
  Encoding enc = encoding ?? new UTF8Encoding(false);
  File.WriteAllText(tmp, content ?? "", enc);
  if (File.Exists(full)) {
   string bak = full + ".bak";
   try {
    File.Replace(tmp, full, bak, true);
    try { if (File.Exists(bak)) File.Delete(bak); } catch { }
    return;
   } catch {
    File.Delete(full);
   }
  }
  File.Move(tmp, full);
 }

 public static int SanitizeModelGeometry(Model m) {
  if (m == null) return 0;
  int fixedCount = 0;
  for (int i = 0; i < m.Vertices.Count; i++) {
   Point3D p = m.Vertices[i];
   if (!Geometry.Finite(p.X) || !Geometry.Finite(p.Y) || !Geometry.Finite(p.Z)) {
    m.Vertices[i] = new Point3D(
     Geometry.Finite(p.X) ? p.X : 0.0,
     Geometry.Finite(p.Y) ? p.Y : 0.0,
     Geometry.Finite(p.Z) ? p.Z : 0.0);
    fixedCount++;
   }
  }
  int vc = m.Vertices.Count;
  List<int[]> validFaces = new List<int[]>(m.Faces.Count);
  for (int f = 0; f < m.Faces.Count; f++) {
   int[] fl = m.Faces[f];
   if (fl == null || fl.Length < 3) { fixedCount++; continue; }
   bool ok = true;
   for (int j = 0; j < fl.Length; j++) {
    if (fl[j] < 0 || fl[j] >= vc) { ok = false; break; }
   }
   if (ok) validFaces.Add(fl); else fixedCount++;
  }
  if (validFaces.Count != m.Faces.Count) {
   m.Faces = validFaces;
   m.InvalidateRegions();
  }
  return fixedCount;
 }
}
}
