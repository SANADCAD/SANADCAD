using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media.Media3D;

namespace CadSketch {
public class SlicerSettings {
 public double LayerHeight = 0.2;
 public double InitialLayerHeight = 0.28;
 public int WallPerimeters = 2;
 public double InfillDensity = 20.0; // percent
 public string InfillPattern = "Grid";
 public double NozzleDiameter = 0.4;
 public double FilamentDiameter = 1.75;
 public double PrintSpeed = 60.0;
 public double TravelSpeed = 120.0;
 public int NozzleTemp = 205;
 public int BedTemp = 60;
 public bool GenerateSupports = true;
 public double OverhangAngleDeg = 45.0;
 public bool GenerateBrim = true;
 public int BrimLines = 3;
}

public class SliceLayer {
 public int Index;
 public double Z;
 public List<List<Point3D>> Perimeters = new List<List<Point3D>>();
 public List<List<Point3D>> InfillLines = new List<List<Point3D>>();
 public List<List<Point3D>> SupportLines = new List<List<Point3D>>();
 public List<List<Point3D>> BrimLoops = new List<List<Point3D>>();
 public double LayerFilamentMeters = 0;
 public double LayerTimeSeconds = 0;
}

public class SlicerResult {
 public List<SliceLayer> Layers = new List<SliceLayer>();
 public double TotalFilamentMeters = 0;
 public double TotalFilamentGrams = 0;
 public double TotalTimeSeconds = 0;
 public int OverhangFaceCount = 0;
 public Rect3D Bounds;
}

public static class SlicerEngine {
 public static SlicerResult Slice(Model model, SlicerSettings settings) {
  if (model == null || model.Faces.Count == 0) throw new Exception("No solid geometry to slice.");
  Rect3D bounds = model.Bounds();
  SlicerResult result = new SlicerResult { Bounds = bounds };

  double zMin = bounds.Z;
  double zMax = bounds.Z + bounds.SizeZ;
  double totalH = zMax - zMin;
  if (totalH <= 1e-4) throw new Exception("Model has zero vertical height.");

  int layerCount = Math.Max(1, (int)Math.Ceiling((totalH - settings.InitialLayerHeight) / settings.LayerHeight) + 1);

  // Pre-triangulate all faces & detect overhangs (> OverhangAngleDeg from vertical)
  List<Point3D[]> triangles = new List<Point3D[]>();
  List<Point3D[]> overhangTriangles = new List<Point3D[]>();
  double overhangNzLimit = -Math.Sin(Math.Max(15.0, Math.Min(80.0, settings.OverhangAngleDeg)) * Math.PI / 180.0);
  for (int f = 0; f < model.Faces.Count; f++) {
   Vector3D fn = model.Normal(f);
   bool isOverhang = fn.Z < overhangNzLimit;
   if (isOverhang) result.OverhangFaceCount++;
   foreach (int[] t in model.Triangles(f)) {
    Point3D[] triPts = new[] { model.Vertices[t[0]], model.Vertices[t[1]], model.Vertices[t[2]] };
    triangles.Add(triPts);
    if (isOverhang) {
     double triMinZ = Math.Min(triPts[0].Z, Math.Min(triPts[1].Z, triPts[2].Z));
     if (triMinZ > zMin + settings.InitialLayerHeight * 1.5) overhangTriangles.Add(triPts);
    }
   }
  }

  double currentZ = zMin + settings.InitialLayerHeight;
  for (int layerIdx = 0; layerIdx < layerCount; layerIdx++) {
   SliceLayer layer = new SliceLayer { Index = layerIdx, Z = currentZ };

   // 1. Cut triangles at currentZ
   List<Tuple<Point3D, Point3D>> rawSegments = new List<Tuple<Point3D, Point3D>>();
   foreach (Point3D[] tri in triangles) {
    double z0 = tri[0].Z, z1 = tri[1].Z, z2 = tri[2].Z;
    double minZ = Math.Min(z0, Math.Min(z1, z2));
    double maxZ = Math.Max(z0, Math.Max(z1, z2));
    if (currentZ < minZ || currentZ > maxZ) continue;

    List<Point3D> cuts = new List<Point3D>();
    CutsEdge(tri[0], tri[1], currentZ, cuts);
    CutsEdge(tri[1], tri[2], currentZ, cuts);
    CutsEdge(tri[2], tri[0], currentZ, cuts);

    if (cuts.Count == 2 && (cuts[0] - cuts[1]).Length > 1e-4) {
     rawSegments.Add(Tuple.Create(cuts[0], cuts[1]));
    }
   }

   // 2. Chain segments into closed perimeter loops
   List<List<Point3D>> perimeters = ChainSegments(rawSegments);
   layer.Perimeters = perimeters;

   // 3. Generate Infill (Grid / Lines)
   if (settings.InfillDensity > 1.0 && perimeters.Count > 0) {
    double spacing = Math.Max(0.5, settings.NozzleDiameter / (settings.InfillDensity / 100.0));
    double angle = (layerIdx % 2 == 0) ? 45.0 : 135.0;
    layer.InfillLines = GenerateInfill(perimeters, bounds, currentZ, spacing, angle);
    if (settings.InfillPattern == "Grid") {
     double crossAngle = angle + 90.0;
     layer.InfillLines.AddRange(GenerateInfill(perimeters, bounds, currentZ, spacing, crossAngle));
    }
   }

   // 3b. Bed Adhesion Brim on Layer 0
   if (layerIdx == 0 && settings.GenerateBrim && settings.BrimLines > 0) {
    for (int bIdx = 1; bIdx <= settings.BrimLines; bIdx++) {
     double off = bIdx * settings.NozzleDiameter * 1.25;
     layer.BrimLoops.Add(new List<Point3D> {
      new Point3D(bounds.X - off, bounds.Y - off, currentZ),
      new Point3D(bounds.X + bounds.SizeX + off, bounds.Y - off, currentZ),
      new Point3D(bounds.X + bounds.SizeX + off, bounds.Y + bounds.SizeY + off, currentZ),
      new Point3D(bounds.X - off, bounds.Y + bounds.SizeY + off, currentZ)
     });
    }
   }

   // 3c. Overhang Support Pillars below steep downward faces
   if (settings.GenerateSupports && overhangTriangles.Count > 0) {
    double supStep = Math.Max(1.6, settings.NozzleDiameter * 5.0);
    foreach (Point3D[] ot in overhangTriangles) {
     Point3D oc = new Point3D((ot[0].X + ot[1].X + ot[2].X) / 3.0, (ot[0].Y + ot[1].Y + ot[2].Y) / 3.0, (ot[0].Z + ot[1].Z + ot[2].Z) / 3.0);
     if (currentZ < oc.Z - settings.LayerHeight * 0.8) {
      double arm = Math.Min(supStep * 0.45, Math.Max(0.4, (ot[1] - ot[0]).Length * 0.3));
      layer.SupportLines.Add(new List<Point3D> { new Point3D(oc.X - arm, oc.Y, currentZ), new Point3D(oc.X + arm, oc.Y, currentZ) });
      layer.SupportLines.Add(new List<Point3D> { new Point3D(oc.X, oc.Y - arm, currentZ), new Point3D(oc.X, oc.Y + arm, currentZ) });
     }
    }
   }

   // Calculate filament & time
   double layerPathLength = 0;
   foreach (var p in layer.Perimeters) {
    for (int i = 0; i < p.Count; i++) {
     layerPathLength += (p[(i + 1) % p.Count] - p[i]).Length;
    }
   }
   foreach (var bLoop in layer.BrimLoops) {
    for (int i = 0; i < bLoop.Count; i++) layerPathLength += (bLoop[(i + 1) % bLoop.Count] - bLoop[i]).Length;
   }
   foreach (var sLine in layer.SupportLines) {
    if (sLine.Count >= 2) layerPathLength += (sLine[1] - sLine[0]).Length;
   }
   foreach (var line in layer.InfillLines) {
    if (line.Count >= 2) layerPathLength += (line[1] - line[0]).Length;
   }

   double beadArea = settings.NozzleDiameter * settings.LayerHeight;
   double filamentArea = Math.PI * Math.Pow(settings.FilamentDiameter / 2.0, 2);
   double filamentExtruded = (layerPathLength * beadArea) / filamentArea;

   layer.LayerFilamentMeters = filamentExtruded / 1000.0; // mm to m
   layer.LayerTimeSeconds = (layerPathLength / settings.PrintSpeed) + 1.5;

   result.TotalFilamentMeters += layer.LayerFilamentMeters;
   result.TotalTimeSeconds += layer.LayerTimeSeconds;
   result.Layers.Add(layer);

   currentZ += settings.LayerHeight;
   if (currentZ > zMax) break;
  }

  // PLA density ~ 1.24 g/cm3 -> 1m of 1.75mm PLA ~ 2.98g
  result.TotalFilamentGrams = result.TotalFilamentMeters * 2.98;
  return result;
 }

 static void CutsEdge(Point3D a, Point3D b, double z, List<Point3D> hits) {
  if (Math.Abs(b.Z - a.Z) < 1e-7) return;
  if ((a.Z <= z && b.Z >= z) || (b.Z <= z && a.Z >= z)) {
   double t = (z - a.Z) / (b.Z - a.Z);
   Point3D p = new Point3D(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, z);
   if (!hits.Any(h => (h - p).Length < 1e-5)) hits.Add(p);
  }
 }

 static List<List<Point3D>> ChainSegments(List<Tuple<Point3D, Point3D>> segments) {
  List<List<Point3D>> loops = new List<List<Point3D>>();
  List<Tuple<Point3D, Point3D>> remaining = new List<Tuple<Point3D, Point3D>>(segments);

  while (remaining.Count > 0) {
   Tuple<Point3D, Point3D> currentSeg = remaining[0];
   remaining.RemoveAt(0);
   List<Point3D> loop = new List<Point3D> { currentSeg.Item1, currentSeg.Item2 };

   bool expanded = true;
   while (expanded) {
    expanded = false;
    Point3D tail = loop[loop.Count - 1];
    int nextIdx = -1;
    bool reverse = false;

    for (int i = 0; i < remaining.Count; i++) {
     if ((remaining[i].Item1 - tail).Length < 1e-3) {
      nextIdx = i; reverse = false; break;
     }
     if ((remaining[i].Item2 - tail).Length < 1e-3) {
      nextIdx = i; reverse = true; break;
     }
    }

    if (nextIdx >= 0) {
     Point3D nextPt = reverse ? remaining[nextIdx].Item1 : remaining[nextIdx].Item2;
     remaining.RemoveAt(nextIdx);
     if ((nextPt - loop[0]).Length < 1e-3) {
      // Loop closed!
      break;
     }
     loop.Add(nextPt);
     expanded = true;
    }
   }

   if (loop.Count >= 3) loops.Add(loop);
  }

  return loops;
 }

 static List<List<Point3D>> GenerateInfill(List<List<Point3D>> perimeters, Rect3D b, double z, double spacing, double angleDeg) {
  List<List<Point3D>> lines = new List<List<Point3D>>();
  double rad = angleDeg * Math.PI / 180.0;
  Vector2D dir = new Vector2D(Math.Cos(rad), Math.Sin(rad));
  Vector2D normal = new Vector2D(-Math.Sin(rad), Math.Cos(rad));

  double diag = Math.Sqrt(b.SizeX * b.SizeX + b.SizeY * b.SizeY);
  Point2D center = new Point2D(b.X + b.SizeX / 2.0, b.Y + b.SizeY / 2.0);

  int lineCount = (int)(diag / spacing) + 1;
  for (int i = -lineCount; i <= lineCount; i++) {
   Point2D p0 = new Point2D(center.X + normal.X * (i * spacing) - dir.X * diag,
                          center.Y + normal.Y * (i * spacing) - dir.Y * diag);
   Point2D p1 = new Point2D(center.X + normal.X * (i * spacing) + dir.X * diag,
                          center.Y + normal.Y * (i * spacing) + dir.Y * diag);

   // Intersect line segment p0-p1 with all perimeter loops
   List<double> ts = new List<double>();
   foreach (var poly in perimeters) {
    for (int j = 0; j < poly.Count; j++) {
     Point2D a = new Point2D(poly[j].X, poly[j].Y);
     Point2D c = new Point2D(poly[(j + 1) % poly.Count].X, poly[(j + 1) % poly.Count].Y);
     double tLine, tEdge;
     if (IntersectSegments(p0, p1, a, c, out tLine, out tEdge)) {
      ts.Add(tLine);
     }
    }
   }

   ts.Sort();
   for (int k = 0; k + 1 < ts.Count; k += 2) {
    Point2D ptA = Lerp(p0, p1, ts[k]);
    Point2D ptB = Lerp(p0, p1, ts[k + 1]);
    if ((ptA - ptB).Length > 0.1) {
     lines.Add(new List<Point3D> {
      new Point3D(ptA.X, ptA.Y, z),
      new Point3D(ptB.X, ptB.Y, z)
     });
    }
   }
  }

  return lines;
 }

 struct Point2D {
  public double X, Y;
  public Point2D(double x, double y) { X = x; Y = y; }
  public static Vector2D operator -(Point2D a, Point2D b) { return new Vector2D(a.X - b.X, a.Y - b.Y); }
 }
 struct Vector2D {
  public double X, Y;
  public Vector2D(double x, double y) { X = x; Y = y; }
  public double Length { get { return Math.Sqrt(X * X + Y * Y); } }
 }
 static Point2D Lerp(Point2D a, Point2D b, double t) { return new Point2D(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t); }

 static bool IntersectSegments(Point2D a, Point2D b, Point2D c, Point2D d, out double t1, out double t2) {
  t1 = t2 = 0;
  double dx1 = b.X - a.X, dy1 = b.Y - a.Y;
  double dx2 = d.X - c.X, dy2 = d.Y - c.Y;
  double denom = dx1 * dy2 - dy1 * dx2;
  if (Math.Abs(denom) < 1e-9) return false;

  double dx3 = a.X - c.X, dy3 = a.Y - c.Y;
  t1 = (dx2 * dy3 - dy2 * dx3) / denom;
  t2 = (dx1 * dy3 - dy1 * dx3) / denom;
  return t1 >= 0 && t1 <= 1 && t2 >= 0 && t2 <= 1;
 }

 public static string ExportGCode(SlicerResult result, SlicerSettings settings, string modelName) {
  StringBuilder sb = new StringBuilder();
  sb.AppendLine("; Generated by CadSketch Pro Slicer");
  sb.AppendLine("; Model: " + modelName);
  sb.AppendLine("; Layers: " + result.Layers.Count);
  sb.AppendLine("; Filament estimated: " + result.TotalFilamentMeters.ToString("0.##") + " m (" + result.TotalFilamentGrams.ToString("0.#") + " g)");
  sb.AppendLine("; Print time estimated: " + TimeSpan.FromSeconds(result.TotalTimeSeconds).ToString(@"hh\:mm\:ss"));
  sb.AppendLine();
  sb.AppendLine("M140 S" + settings.BedTemp + " ; Set bed temperature");
  sb.AppendLine("M104 S" + settings.NozzleTemp + " ; Set extruder temperature");
  sb.AppendLine("G28 ; Home all axes");
  sb.AppendLine("G1 Z5.0 F3000 ; Move Z up slightly");
  sb.AppendLine("M190 S" + settings.BedTemp + " ; Wait for bed temp");
  sb.AppendLine("M109 S" + settings.NozzleTemp + " ; Wait for extruder temp");
  sb.AppendLine("G92 E0 ; Reset extruder");
  sb.AppendLine("M82 ; Absolute extrusion mode");
  sb.AppendLine("G1 F" + (int)(settings.PrintSpeed * 60));
  sb.AppendLine();

  double eTotal = 0;
  double beadArea = settings.NozzleDiameter * settings.LayerHeight;
  double filamentArea = Math.PI * Math.Pow(settings.FilamentDiameter / 2.0, 2);

  foreach (SliceLayer layer in result.Layers) {
   sb.AppendLine("; --- LAYER " + layer.Index + " (Z = " + layer.Z.ToString("0.###", CultureInfo.InvariantCulture) + ") ---");
   sb.AppendLine("G1 Z" + layer.Z.ToString("0.###", CultureInfo.InvariantCulture) + " F1200");

   // Outer Perimeters
   foreach (var poly in layer.Perimeters) {
    if (poly.Count < 2) continue;
    // Travel move to start
    sb.AppendLine("G0 X" + poly[0].X.ToString("0.###", CultureInfo.InvariantCulture) +
                  " Y" + poly[0].Y.ToString("0.###", CultureInfo.InvariantCulture) +
                  " F" + (int)(settings.TravelSpeed * 60));

    for (int i = 0; i < poly.Count; i++) {
     Point3D next = poly[(i + 1) % poly.Count];
     double dist = (next - poly[i]).Length;
     eTotal += (dist * beadArea) / filamentArea;
     sb.AppendLine("G1 X" + next.X.ToString("0.###", CultureInfo.InvariantCulture) +
                   " Y" + next.Y.ToString("0.###", CultureInfo.InvariantCulture) +
                   " E" + eTotal.ToString("0.####", CultureInfo.InvariantCulture) +
                   " F" + (int)(settings.PrintSpeed * 60));
    }
   }

   // Brim & Support Lines
   foreach (var bPoly in layer.BrimLoops) {
    if (bPoly.Count < 2) continue;
    sb.AppendLine("; TYPE:BRIM");
    sb.AppendLine("G0 X" + bPoly[0].X.ToString("0.###", CultureInfo.InvariantCulture) + " Y" + bPoly[0].Y.ToString("0.###", CultureInfo.InvariantCulture) + " F" + (int)(settings.TravelSpeed * 60));
    for (int i = 0; i < bPoly.Count; i++) {
     Point3D next = bPoly[(i + 1) % bPoly.Count];
     eTotal += ((next - bPoly[i]).Length * beadArea) / filamentArea;
     sb.AppendLine("G1 X" + next.X.ToString("0.###", CultureInfo.InvariantCulture) + " Y" + next.Y.ToString("0.###", CultureInfo.InvariantCulture) + " E" + eTotal.ToString("0.####", CultureInfo.InvariantCulture) + " F" + (int)(settings.PrintSpeed * 45));
    }
   }
   foreach (var sLine in layer.SupportLines) {
    if (sLine.Count < 2) continue;
    sb.AppendLine("; TYPE:SUPPORT");
    sb.AppendLine("G0 X" + sLine[0].X.ToString("0.###", CultureInfo.InvariantCulture) + " Y" + sLine[0].Y.ToString("0.###", CultureInfo.InvariantCulture) + " F" + (int)(settings.TravelSpeed * 60));
    eTotal += ((sLine[1] - sLine[0]).Length * beadArea * 0.8) / filamentArea;
    sb.AppendLine("G1 X" + sLine[1].X.ToString("0.###", CultureInfo.InvariantCulture) + " Y" + sLine[1].Y.ToString("0.###", CultureInfo.InvariantCulture) + " E" + eTotal.ToString("0.####", CultureInfo.InvariantCulture) + " F" + (int)(settings.PrintSpeed * 50));
   }

   // Infill Lines
   foreach (var line in layer.InfillLines) {
    if (line.Count < 2) continue;
    sb.AppendLine("G0 X" + line[0].X.ToString("0.###", CultureInfo.InvariantCulture) +
                  " Y" + line[0].Y.ToString("0.###", CultureInfo.InvariantCulture) +
                  " F" + (int)(settings.TravelSpeed * 60));
    double dist = (line[1] - line[0]).Length;
    eTotal += (dist * beadArea) / filamentArea;
    sb.AppendLine("G1 X" + line[1].X.ToString("0.###", CultureInfo.InvariantCulture) +
                  " Y" + line[1].Y.ToString("0.###", CultureInfo.InvariantCulture) +
                  " E" + eTotal.ToString("0.####", CultureInfo.InvariantCulture) +
                  " F" + (int)(settings.PrintSpeed * 60));
   }
  }

  sb.AppendLine();
  sb.AppendLine("; --- End of Print ---");
  sb.AppendLine("G91 ; Relative positioning");
  sb.AppendLine("G1 E-2 F2700 ; Retract");
  sb.AppendLine("G1 Z+10 F3000 ; Move up");
  sb.AppendLine("G28 X0 Y0 ; Park head");
  sb.AppendLine("M104 S0 ; Turn off extruder");
  sb.AppendLine("M140 S0 ; Turn off bed");
  sb.AppendLine("M84 ; Disable motors");

  return sb.ToString();
 }
}
}
