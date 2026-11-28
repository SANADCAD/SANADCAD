$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('System.dll', 'System.Core.dll', 'System.Xaml.dll', 'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }

$testSource = @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;
using CadSketch;

class Program {
    [STAThread]
    static int Main() {
        int failed = 0;

        Console.WriteLine("=== TEST 1: Two 2D profiles touching along half-edge ===");
        {
            var scene = new Scene();
            var ws = new Workspace(scene);
            // Profile 1: (0,0) to (20,10). Edge at Y=10 goes from (0,10) to (20,10) [length 20]
            var m1 = Model.Profile(new[] {
                new Point3D(0, 0, 0), new Point3D(20, 0, 0), new Point3D(20, 10, 0), new Point3D(0, 10, 0)
            }, "Rect1");
            // Profile 2: (0,10) to (10,20). Touches along (0,10) to (10,10) [length 10, half-edge]
            var m2 = Model.Profile(new[] {
                new Point3D(0, 10, 0), new Point3D(10, 10, 0), new Point3D(10, 20, 0), new Point3D(0, 20, 0)
            }, "Rect2");
            scene.Add(m1);
            scene.Add(m2);

            // Verify both shapes now share the midpoint (10, 10, 0)
            bool m1HasMid = m1.Vertices.Any(v => (v - new Point3D(10, 10, 0)).Length < 1e-4);
            bool m2HasMid = m2.Vertices.Any(v => (v - new Point3D(10, 10, 0)).Length < 1e-4);
            if (!m1HasMid || !m2HasMid) {
                Console.WriteLine("FAIL: Shapes do not both share the midpoint vertex (10, 10, 0)");
                failed++;
            } else {
                Console.WriteLine("PASS: Both shapes share the midpoint vertex (10, 10, 0) as a conformed vertex");
            }

            // Merge the two surfaces
            ws.MergeTwoFacesOrObjects(0, 0, 1, 0);
            if (scene.Items.Count != 1) {
                Console.WriteLine("FAIL: Expected 1 merged item in scene, found " + scene.Items.Count);
                failed++;
            } else {
                Console.WriteLine("PASS: Two 2D profiles merged into 1 shape");
                Model res = scene.Items[0];
                bool resHasMid = res.Vertices.Any(v => (v - new Point3D(10, 10, 0)).Length < 1e-4);
                if (res.Faces.Count == 1 && resHasMid) {
                    Console.WriteLine("PASS: Merged profile has 1 face and preserves the midpoint vertex (10, 10, 0)");
                } else {
                    Console.WriteLine("FAIL: Merged profile has faces=" + res.Faces.Count + " hasMid=" + resHasMid);
                    failed++;
                }
            }
        }

        Console.WriteLine("\n=== TEST 2: Two 3D solids touching along half-face / half-edge ===");
        {
            var scene = new Scene();
            var ws = new Workspace(scene);
            // Box 1: 20x10x10
            Model b1 = ModelIO.Box("Box1", 0, 0, 0, 20, 10, 10, System.Windows.Media.Colors.Silver);
            // Box 2: 10x10x10 touching Box 1 at Y=10 for X in [0..10] (half-edge contact)
            Model b2 = ModelIO.Box("Box2", 0, 10, 0, 10, 10, 10, System.Windows.Media.Colors.Silver);
            scene.Add(b1);
            scene.Add(b2);

            // Find contact faces
            int f1 = -1, f2 = -1;
            for (int i = 0; i < b1.Faces.Count; i++) if (b1.Normal(i).Y > 0.99 && Math.Abs(b1.Vertices[b1.Faces[i][0]].Y - 10) < 1e-4) f1 = i;
            for (int i = 0; i < b2.Faces.Count; i++) if (b2.Normal(i).Y < -0.99 && Math.Abs(b2.Vertices[b2.Faces[i][0]].Y - 10) < 1e-4) f2 = i;

            // Merge touching faces of the two solids
            ws.MergeTwoFacesOrObjects(0, f1, 1, f2);

            if (scene.Items.Count != 1) {
                Console.WriteLine("FAIL: Solids were not merged into 1 object; count=" + scene.Items.Count);
                failed++;
            } else {
                Console.WriteLine("PASS: Solids unified into 1 object in scene");
                Model res = scene.Items[0];
                var rep = MeshHealth.Inspect(res);
                if (res.IsClosed() && rep.Printable && rep.BoundaryEdges == 0) {
                    Console.WriteLine("PASS: Merged solid is 100% closed, printable, and watertight (BoundaryEdges=0)");
                } else {
                    Console.WriteLine("FAIL: Merged solid is open; BoundaryEdges=" + rep.BoundaryEdges + " NonManifold=" + rep.NonManifoldEdges);
                    failed++;
                }
                bool hasMid = res.Vertices.Any(v => (v - new Point3D(10, 10, 10)).Length < 1e-4);
                if (hasMid) {
                    Console.WriteLine("PASS: Unified solid includes the midpoint contact vertex (10, 10, 10)");
                } else {
                    Console.WriteLine("FAIL: Midpoint vertex missing from solid");
                    failed++;
                }
            }
        }

        Console.WriteLine("\n=== TEST 3: Box and overhanging Cylinder touching along edge ===");
        {
            var scene = new Scene();
            var ws = new Workspace(scene);
            Model box = ModelIO.Box("Box", 0, 0, 0, 20, 20, 10, System.Windows.Media.Colors.Silver);
            Model circ = ModelIO.Circle(new Point3D(0, 10, 10), new Vector3D(1, 0, 0), new Vector3D(0, 1, 0), 5);
            int cap;
            Model cyl = circ.RegionSolid(0, 10, out cap);
            scene.Add(box);
            scene.Add(cyl);

            int boxTop = -1, cylBot = -1;
            for (int i = 0; i < box.Faces.Count; i++) if (box.Normal(i).Z > 0.99 && Math.Abs(box.Vertices[box.Faces[i][0]].Z - 10) < 1e-4) boxTop = i;
            for (int i = 0; i < cyl.Faces.Count; i++) if (cyl.Normal(i).Z < -0.99 && Math.Abs(cyl.Vertices[cyl.Faces[i][0]].Z - 10) < 1e-4) cylBot = i;

            ws.MergeTwoFacesOrObjects(0, boxTop, 1, cylBot);
            if (scene.Items.Count != 1) {
                Console.WriteLine("FAIL: Box and cylinder not merged into 1 item");
                failed++;
            } else {
                Console.WriteLine("PASS: Box and cylinder merged into 1 solid");
                Model res = scene.Items[0];
                var rep = MeshHealth.Inspect(res);
                if (res.IsClosed() && rep.Printable && rep.BoundaryEdges == 0) {
                    Console.WriteLine("PASS: Box + Cylinder solid is 100% closed watertight mesh with 0 open boundary edges");
                } else {
                    Console.WriteLine("FAIL: Box + Cylinder has BoundaryEdges=" + rep.BoundaryEdges);
                    failed++;
                }
            }
        }

        Console.WriteLine("\n=== TEST 4: Same object 2 coplanar faces meeting along half-edge ===");
        {
            var scene = new Scene();
            var ws = new Workspace(scene);
            // Create a planar surface model with 2 coplanar faces meeting along half-edge
            var f1 = new[] { new Point3D(0,0,0), new Point3D(20,0,0), new Point3D(20,10,0), new Point3D(0,10,0) };
            var f2 = new[] { new Point3D(0,10,0), new Point3D(10,10,0), new Point3D(10,20,0), new Point3D(0,20,0) };
            Model surf = new Model { Name = "TwoFaces" };
            surf.Vertices.AddRange(f1);
            surf.Faces.Add(new[] { 0, 1, 2, 3 });
            int baseIdx = surf.Vertices.Count;
            surf.Vertices.AddRange(f2);
            surf.Faces.Add(new[] { baseIdx, baseIdx + 1, baseIdx + 2, baseIdx + 3 });
            surf.CompactVertices();
            scene.Add(surf);

            ws.MergeTwoFacesOrObjects(0, 0, 0, 1);
            Model merged = scene.Items[0];
            if (merged.Faces.Count == 1) {
                Console.WriteLine("PASS: Two coplanar faces merged into 1 continuous face on same object");
                bool hasMid = merged.Vertices.Any(v => (v - new Point3D(10, 10, 0)).Length < 1e-4);
                if (hasMid) Console.WriteLine("PASS: Merged surface contains midpoint (10, 10, 0)");
                else { Console.WriteLine("FAIL: Midpoint missing from merged surface"); failed++; }
            } else {
                Console.WriteLine("FAIL: Expected 1 face, found " + merged.Faces.Count);
                failed++;
            }
        }

        Console.WriteLine("\n=== TEST 5: Two squares touching at midpoint -> splits edge -> deleting shared edge creates 1 face ===");
        {
            var scene = new Scene();
            var ws = new Workspace(scene);
            // Square 1: (0,0) to (10,10). Right edge is (10,0)->(10,10)
            var sq1 = Model.Profile(new[] {
                new Point3D(0, 0, 0), new Point3D(10, 0, 0), new Point3D(10, 10, 0), new Point3D(0, 10, 0)
            }, "Square1");
            // Square 2: starts at midpoint (10,5) of Square 1's right edge, goes to (20,15)
            var sq2 = Model.Profile(new[] {
                new Point3D(10, 5, 0), new Point3D(20, 5, 0), new Point3D(20, 15, 0), new Point3D(10, 15, 0)
            }, "Square2");
            scene.Add(sq1);
            scene.Add(sq2);

            // 1. Verify Square 1's right edge was split at (10,5) into two edges: (10,0)-(10,5) and (10,5)-(10,10)
            var sq1Edges = sq1.Edges();
            bool hasLowerHalf = sq1Edges.Any(e => ((e.A - new Point3D(10,0,0)).Length < 1e-3 && (e.B - new Point3D(10,5,0)).Length < 1e-3) ||
                                                  ((e.B - new Point3D(10,0,0)).Length < 1e-3 && (e.A - new Point3D(10,5,0)).Length < 1e-3));
            bool hasSharedHalf = sq1Edges.Any(e => ((e.A - new Point3D(10,5,0)).Length < 1e-3 && (e.B - new Point3D(10,10,0)).Length < 1e-3) ||
                                                   ((e.B - new Point3D(10,5,0)).Length < 1e-3 && (e.A - new Point3D(10,10,0)).Length < 1e-3));
            if (hasLowerHalf && hasSharedHalf) {
                Console.WriteLine("PASS: Midpoint contact at (10,5) split Square 1 edge into (10,0)-(10,5) and (10,5)-(10,10)");
            } else {
                Console.WriteLine("FAIL: Square 1 edge was not split at midpoint (10,5)");
                failed++;
            }

            // 2. Select the shared edge (10,5)-(10,10) and delete it -> must merge into 1 object with 1 face!
            int va = -1, vb = -1;
            for (int i = 0; i < sq1.Vertices.Count; i++) {
                if ((sq1.Vertices[i] - new Point3D(10, 5, 0)).Length < 1e-3) va = i;
                if ((sq1.Vertices[i] - new Point3D(10, 10, 0)).Length < 1e-3) vb = i;
            }
            ws.SelectPick(new Pick { Object = 0, Face = -1, EdgeA = Math.Min(va, vb), EdgeB = Math.Max(va, vb) }, System.Windows.Input.ModifierKeys.None);
            ws.Delete();

            if (scene.Items.Count == 1 && scene.Items[0].Faces.Count == 1) {
                double area = scene.Items[0].FaceArea(0);
                Console.WriteLine("PASS: Deleting shared edge (10,5)-(10,10) merged both squares into 1 single face (area=" + area + ")");
                if (Math.Abs(area - 200.0) > 0.01) {
                    Console.WriteLine("FAIL: Expected combined area 200, got " + area);
                    failed++;
                }
            } else {
                Console.WriteLine("FAIL: Deleting shared edge did not produce 1 object with 1 face; items=" + scene.Items.Count + ", faces=" + (scene.Items.Count > 0 ? scene.Items[0].Faces.Count : 0));
                failed++;
            }
        }

        Console.WriteLine("\nFINAL RESULT: " + (failed == 0 ? "ALL TESTS PASSED" : (failed + " TESTS FAILED")));
        return failed;
    }
}
'@

Set-Content -Path scratch_test_runner.cs -Value $testSource
& (Join-Path $framework 'csc.exe') /nologo /out:scratch_test_runner.exe /reference:CadSketch-Realism.exe $refs scratch_test_runner.cs
if ($LASTEXITCODE -ne 0) {
    Write-Host "Compilation failed"
    exit 1
}

.\scratch_test_runner.exe
$res = $LASTEXITCODE
Remove-Item scratch_test_runner.cs, scratch_test_runner.exe -ErrorAction SilentlyContinue
exit $res
