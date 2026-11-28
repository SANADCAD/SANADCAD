using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;

namespace CadSketch {
// Fast Top-Down 3D Bounding Volume Hierarchy (BVH) Spatial Accelerator
// Turns O(N) ray picking and O(N^2) spatial proximity/clash queries into O(log N) for large CAD scenes!
public sealed class SceneBvh {
 struct Node {
  public double MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
  public int Left, Right; // If LeafCount > 0: Left = start index in indices[], Right = count
  public bool IsLeaf;
 }

 Node[] nodes;
 int[] indices;
 int nodeCount;

 public int ObjectCount { get { return indices != null ? indices.Length : 0; } }

 public static SceneBvh Build(IList<Model> models) {
  SceneBvh bvh = new SceneBvh();
  if (models == null || models.Count == 0) {
   bvh.nodes = new Node[0];
   bvh.indices = new int[0];
   return bvh;
  }

  List<int> valid = new List<int>(models.Count);
  Rect3D[] boxes = new Rect3D[models.Count];
  Point3D[] centroids = new Point3D[models.Count];
  for (int i = 0; i < models.Count; i++) {
   Model m = models[i];
   if (m == null || !m.Visible || m.Faces.Count == 0) continue;
   Rect3D b = m.Bounds();
   if (b.IsEmpty) continue;
   boxes[i] = b;
   centroids[i] = new Point3D(b.X + b.SizeX * 0.5, b.Y + b.SizeY * 0.5, b.Z + b.SizeZ * 0.5);
   valid.Add(i);
  }

  bvh.indices = valid.ToArray();
  bvh.nodes = new Node[Math.Max(1, valid.Count * 2)];
  bvh.nodeCount = 0;
  if (valid.Count > 0) bvh.BuildRecursive(0, valid.Count, boxes, centroids);
  return bvh;
 }

 int BuildRecursive(int start, int count, Rect3D[] boxes, Point3D[] centroids) {
  int idx = nodeCount++;
  double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
  double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;
  double cMinX = double.PositiveInfinity, cMinY = double.PositiveInfinity, cMinZ = double.PositiveInfinity;
  double cMaxX = double.NegativeInfinity, cMaxY = double.NegativeInfinity, cMaxZ = double.NegativeInfinity;

  for (int i = start; i < start + count; i++) {
   int mIdx = indices[i];
   Rect3D b = boxes[mIdx];
   if (b.X < minX) minX = b.X; if (b.Y < minY) minY = b.Y; if (b.Z < minZ) minZ = b.Z;
   double bx1 = b.X + b.SizeX, by1 = b.Y + b.SizeY, bz1 = b.Z + b.SizeZ;
   if (bx1 > maxX) maxX = bx1; if (by1 > maxY) maxY = by1; if (bz1 > maxZ) maxZ = bz1;
   Point3D c = centroids[mIdx];
   if (c.X < cMinX) cMinX = c.X; if (c.Y < cMinY) cMinY = c.Y; if (c.Z < cMinZ) cMinZ = c.Z;
   if (c.X > cMaxX) cMaxX = c.X; if (c.Y > cMaxY) cMaxY = c.Y; if (c.Z > cMaxZ) cMaxZ = c.Z;
  }

  nodes[idx] = new Node { MinX = minX, MinY = minY, MinZ = minZ, MaxX = maxX, MaxY = maxY, MaxZ = maxZ };
  if (count <= 4) {
   nodes[idx].IsLeaf = true;
   nodes[idx].Left = start;
   nodes[idx].Right = count;
   return idx;
  }

  double ex = cMaxX - cMinX, ey = cMaxY - cMinY, ez = cMaxZ - cMinZ;
  int axis = ex >= ey && ex >= ez ? 0 : (ey >= ez ? 1 : 2);
  double split = axis == 0 ? (cMinX + cMaxX) * 0.5 : (axis == 1 ? (cMinY + cMaxY) * 0.5 : (cMinZ + cMaxZ) * 0.5);

  int mid = start;
  for (int i = start; i < start + count; i++) {
   Point3D c = centroids[indices[i]];
   double cv = axis == 0 ? c.X : (axis == 1 ? c.Y : c.Z);
   if (cv < split) {
    int tmp = indices[i]; indices[i] = indices[mid]; indices[mid] = tmp;
    mid++;
   }
  }
  int leftCount = mid - start;
  if (leftCount == 0 || leftCount == count) leftCount = count / 2;

  int leftChild = BuildRecursive(start, leftCount, boxes, centroids);
  int rightChild = BuildRecursive(start + leftCount, count - leftCount, boxes, centroids);
  nodes[idx].IsLeaf = false;
  nodes[idx].Left = leftChild;
  nodes[idx].Right = rightChild;
  return idx;
 }

 // O(log N) Ray-BVH query returning candidate model indices whose AABBs intersect the ray
 public void QueryRay(Ray3 ray, double maxT, List<int> results) {
  if (results == null || nodeCount == 0) return;
  double invX = Math.Abs(ray.Direction.X) < 1e-12 ? 1e18 : 1.0 / ray.Direction.X;
  double invY = Math.Abs(ray.Direction.Y) < 1e-12 ? 1e18 : 1.0 / ray.Direction.Y;
  double invZ = Math.Abs(ray.Direction.Z) < 1e-12 ? 1e18 : 1.0 / ray.Direction.Z;

  int[] stack = new int[64];
  int sp = 0;
  stack[sp++] = 0;
  while (sp > 0) {
   int ni = stack[--sp];
   Node n = nodes[ni];
   if (!RayHitsNode(ray.Origin, invX, invY, invZ, n, maxT)) continue;
   if (n.IsLeaf) {
    for (int i = 0; i < n.Right; i++) results.Add(indices[n.Left + i]);
   } else {
    if (sp + 2 <= stack.Length) {
     stack[sp++] = n.Left;
     stack[sp++] = n.Right;
    }
   }
  }
 }

 // O(log N) AABB-BVH spatial overlap query for fast snapping, imprinting, and clash detection
 public void QueryBox(Rect3D q, double pad, List<int> results) {
  if (results == null || nodeCount == 0 || q.IsEmpty) return;
  double qx0 = q.X - pad, qx1 = q.X + q.SizeX + pad;
  double qy0 = q.Y - pad, qy1 = q.Y + q.SizeY + pad;
  double qz0 = q.Z - pad, qz1 = q.Z + q.SizeZ + pad;

  int[] stack = new int[64];
  int sp = 0;
  stack[sp++] = 0;
  while (sp > 0) {
   int ni = stack[--sp];
   Node n = nodes[ni];
   if (n.MaxX < qx0 || n.MinX > qx1 || n.MaxY < qy0 || n.MinY > qy1 || n.MaxZ < qz0 || n.MinZ > qz1) continue;
   if (n.IsLeaf) {
    for (int i = 0; i < n.Right; i++) results.Add(indices[n.Left + i]);
   } else {
    if (sp + 2 <= stack.Length) {
     stack[sp++] = n.Left;
     stack[sp++] = n.Right;
    }
   }
  }
 }

 static bool RayHitsNode(Point3D o, double invX, double invY, double invZ, Node n, double maxT) {
  double t1 = (n.MinX - o.X) * invX, t2 = (n.MaxX - o.X) * invX;
  double tmin = Math.Min(t1, t2), tmax = Math.Max(t1, t2);
  double ty1 = (n.MinY - o.Y) * invY, ty2 = (n.MaxY - o.Y) * invY;
  tmin = Math.Max(tmin, Math.Min(ty1, ty2));
  tmax = Math.Min(tmax, Math.Max(ty1, ty2));
  double tz1 = (n.MinZ - o.Z) * invZ, tz2 = (n.MaxZ - o.Z) * invZ;
  tmin = Math.Max(tmin, Math.Min(tz1, tz2));
  tmax = Math.Min(tmax, Math.Max(tz1, tz2));
  return tmax >= Math.Max(0.0, tmin) && tmin <= maxT;
 }
}
}
