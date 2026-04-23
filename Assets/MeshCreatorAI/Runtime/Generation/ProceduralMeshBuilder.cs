using System.Collections.Generic;
using UnityEngine;

namespace MeshCreatorAI
{
    /// <summary>
    /// Builds a GameObject hierarchy with MeshFilter/MeshRenderer components from a
    /// <see cref="SceneSpec"/>. Walls are generated as solid thickness boxes so both the
    /// interior and exterior faces are visible ("ander se aur baher se dono terf se").
    ///
    /// Openings (doors/windows) are handled by splitting a wall into multiple box
    /// segments (left, right, header, optional sill) — no CSG required.
    /// </summary>
    public static class ProceduralMeshBuilder
    {
        private static Material s_defaultMaterial;

        public static Material DefaultMaterial()
        {
            if (s_defaultMaterial != null) return s_defaultMaterial;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                         ?? Shader.Find("HDRP/Lit")
                         ?? Shader.Find("Standard")
                         ?? Shader.Find("Unlit/Color");
            s_defaultMaterial = new Material(shader) { name = "MeshCreatorAI_Default" };
            return s_defaultMaterial;
        }

        public static GameObject Build(SceneSpec spec, Transform parent)
        {
            var root = new GameObject("MeshCreatorAI_Build");
            if (parent != null) root.transform.SetParent(parent, false);

            if (spec == null) return root;

            if (spec.exterior != null)
            {
                var ext = BuildExterior(spec.exterior);
                ext.transform.SetParent(root.transform, false);
            }

            if (spec.rooms != null)
            {
                for (int i = 0; i < spec.rooms.Length; i++)
                {
                    var r = spec.rooms[i];
                    if (r == null) continue;
                    var go = BuildRoom(r, i);
                    go.transform.SetParent(root.transform, false);
                }
            }

            if (spec.details != null)
            {
                for (int i = 0; i < spec.details.Length; i++)
                {
                    var d = spec.details[i];
                    if (d == null) continue;
                    var go = BuildDetail(d, i);
                    go.transform.SetParent(root.transform, false);
                }
            }

            return root;
        }

        // ------------------------------------------------------------------
        // Exterior
        // ------------------------------------------------------------------

        private static GameObject BuildExterior(ExteriorSpec ext)
        {
            var go = new GameObject("Exterior");
            Vector2[] poly = ResolveExteriorPolygon(ext);
            float t = Mathf.Max(0.02f, ext.wallThickness);
            float h = Mathf.Max(0.1f, ext.height);

            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % poly.Length];
                var wall = BuildWall(a, b, t, h, null);
                wall.name = $"ExteriorWall_{i}";
                wall.transform.SetParent(go.transform, false);
            }

            var floor = BuildFloor(poly, 0f, 0.1f);
            floor.name = "Floor";
            floor.transform.SetParent(go.transform, false);

            if (ext.roof != "none")
            {
                var roof = BuildFloor(poly, h, 0.15f);
                roof.name = "Roof";
                roof.transform.SetParent(go.transform, false);
            }

            return go;
        }

        private static Vector2[] ResolveExteriorPolygon(ExteriorSpec ext)
        {
            if (ext.shape == "polygon" && ext.polygon != null && ext.polygon.Length >= 3)
            {
                var v = new Vector2[ext.polygon.Length];
                for (int i = 0; i < v.Length; i++) v[i] = new Vector2(ext.polygon[i].x, ext.polygon[i].z);
                return v;
            }

            float w = Mathf.Max(0.5f, ext.width);
            float d = Mathf.Max(0.5f, ext.depth);
            float hx = w * 0.5f;
            float hz = d * 0.5f;
            return new[]
            {
                new Vector2(-hx, -hz),
                new Vector2( hx, -hz),
                new Vector2( hx,  hz),
                new Vector2(-hx,  hz),
            };
        }

        // ------------------------------------------------------------------
        // Room
        // ------------------------------------------------------------------

        private static GameObject BuildRoom(RoomSpec room, int index)
        {
            var go = new GameObject(string.IsNullOrEmpty(room.name) ? $"Room_{index}" : room.name);
            if (room.footprint == null || room.footprint.Length < 3)
            {
                return go;
            }

            var poly = new Vector2[room.footprint.Length];
            for (int i = 0; i < poly.Length; i++)
            {
                poly[i] = new Vector2(room.footprint[i].x, room.footprint[i].z);
            }

            float t = Mathf.Max(0.02f, room.wallThickness);
            float h = Mathf.Max(0.1f, room.height);

            // Floor at floorY
            var floor = BuildFloor(poly, room.floorY, 0.05f);
            floor.name = "Floor";
            floor.transform.SetParent(go.transform, false);

            // Walls: index i spans footprint[i] -> footprint[(i+1) % N].
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % poly.Length];
                var openings = FilterOpenings(room.openings, i);
                var wall = BuildWall(a, b, t, h, openings);
                wall.transform.localPosition = new Vector3(0f, room.floorY, 0f);
                wall.name = $"Wall_{i}";
                wall.transform.SetParent(go.transform, false);
            }

            return go;
        }

        private static List<OpeningSpec> FilterOpenings(OpeningSpec[] all, int wallIndex)
        {
            var result = new List<OpeningSpec>();
            if (all == null) return result;
            foreach (var o in all)
            {
                if (o != null && o.wallIndex == wallIndex) result.Add(o);
            }
            result.Sort((x, y) => x.offset.CompareTo(y.offset));
            return result;
        }

        // ------------------------------------------------------------------
        // Wall (solid thickness box split around openings)
        // ------------------------------------------------------------------

        private static GameObject BuildWall(Vector2 a, Vector2 b, float thickness, float height,
            List<OpeningSpec> openings)
        {
            var wallGO = new GameObject("Wall");
            var a3 = new Vector3(a.x, 0f, a.y);
            var b3 = new Vector3(b.x, 0f, b.y);
            Vector3 delta = b3 - a3;
            float length = delta.magnitude;
            if (length < 1e-4f) return wallGO;

            wallGO.transform.position = a3;
            wallGO.transform.rotation = Quaternion.LookRotation(delta / length, Vector3.up);

            // Local frame inside wall: +Z runs along the wall, +X is outward, +Y is up.
            var segments = new List<Segment>();
            float cursor = 0f;
            if (openings != null)
            {
                foreach (var op in openings)
                {
                    float start = Mathf.Clamp(op.offset, 0f, length);
                    float end = Mathf.Clamp(op.offset + op.width, 0f, length);
                    if (end <= start) continue;

                    if (start > cursor)
                        segments.Add(new Segment(cursor, start - cursor, 0f, height));

                    if (op.bottom > 0.001f)
                        segments.Add(new Segment(start, end - start, 0f, op.bottom));

                    float top = op.bottom + op.height;
                    if (top < height - 0.001f)
                        segments.Add(new Segment(start, end - start, top, height - top));

                    cursor = end;
                }
            }

            if (cursor < length - 0.001f)
                segments.Add(new Segment(cursor, length - cursor, 0f, height - 0f));

            for (int i = 0; i < segments.Count; i++)
            {
                var seg = segments[i];
                if (seg.ZLen < 0.01f || seg.YLen < 0.01f) continue;
                var center = new Vector3(0f,
                                         seg.YStart + seg.YLen * 0.5f,
                                         seg.ZStart + seg.ZLen * 0.5f);
                var size = new Vector3(thickness, seg.YLen, seg.ZLen);
                var box = CreateBoxGameObject("Seg_" + i, center, size);
                box.transform.SetParent(wallGO.transform, false);
            }

            return wallGO;
        }

        private readonly struct Segment
        {
            public readonly float ZStart, ZLen, YStart, YLen;

            public Segment(float zStart, float zLen, float yStart, float yLen)
            {
                ZStart = zStart; ZLen = zLen; YStart = yStart; YLen = yLen;
            }
        }

        // ------------------------------------------------------------------
        // Floor / roof slab
        // ------------------------------------------------------------------

        private static GameObject BuildFloor(Vector2[] polygon, float y, float thickness)
        {
            var go = new GameObject("Slab");
            var mesh = new Mesh { name = "Slab" };

            var triIndices = EarClip(polygon);
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            // Top face (y + thickness/2) with normal up.
            float top = y + thickness * 0.5f;
            float bottom = y - thickness * 0.5f;

            int topStart = verts.Count;
            for (int i = 0; i < polygon.Length; i++)
            {
                verts.Add(new Vector3(polygon[i].x, top, polygon[i].y));
                norms.Add(Vector3.up);
                uvs.Add(new Vector2(polygon[i].x, polygon[i].y));
            }
            for (int i = 0; i < triIndices.Count; i += 3)
            {
                tris.Add(topStart + triIndices[i]);
                tris.Add(topStart + triIndices[i + 1]);
                tris.Add(topStart + triIndices[i + 2]);
            }

            // Bottom face (normal down, reversed winding).
            int bottomStart = verts.Count;
            for (int i = 0; i < polygon.Length; i++)
            {
                verts.Add(new Vector3(polygon[i].x, bottom, polygon[i].y));
                norms.Add(Vector3.down);
                uvs.Add(new Vector2(polygon[i].x, polygon[i].y));
            }
            for (int i = 0; i < triIndices.Count; i += 3)
            {
                tris.Add(bottomStart + triIndices[i]);
                tris.Add(bottomStart + triIndices[i + 2]);
                tris.Add(bottomStart + triIndices[i + 1]);
            }

            // Side faces (quads for each edge). Each side gets unique vertices so normals are crisp.
            for (int i = 0; i < polygon.Length; i++)
            {
                Vector2 p0 = polygon[i];
                Vector2 p1 = polygon[(i + 1) % polygon.Length];
                Vector3 edge = new Vector3(p1.x - p0.x, 0f, p1.y - p0.y);
                Vector3 normal = Vector3.Cross(Vector3.up, edge).normalized;

                int baseIdx = verts.Count;
                verts.Add(new Vector3(p0.x, bottom, p0.y));
                verts.Add(new Vector3(p1.x, bottom, p1.y));
                verts.Add(new Vector3(p1.x, top, p1.y));
                verts.Add(new Vector3(p0.x, top, p0.y));
                for (int k = 0; k < 4; k++) norms.Add(normal);
                uvs.Add(new Vector2(0, 0));
                uvs.Add(new Vector2(1, 0));
                uvs.Add(new Vector2(1, 1));
                uvs.Add(new Vector2(0, 1));

                tris.Add(baseIdx); tris.Add(baseIdx + 2); tris.Add(baseIdx + 1);
                tris.Add(baseIdx); tris.Add(baseIdx + 3); tris.Add(baseIdx + 2);
            }

            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = DefaultMaterial();
            return go;
        }

        // ------------------------------------------------------------------
        // Detail primitives
        // ------------------------------------------------------------------

        private static GameObject BuildDetail(DetailSpec d, int index)
        {
            GameObject go;
            switch ((d.type ?? "box").ToLowerInvariant())
            {
                case "sphere":
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    break;
                case "cylinder":
                    go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    break;
                default:
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    break;
            }
            // Remove the primitive collider so "empty" details don't block navigation.
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            go.name = $"{d.type}_{index}";
            go.transform.position = new Vector3(d.px, d.py, d.pz);
            go.transform.localScale = new Vector3(Mathf.Max(0.001f, d.sx),
                                                  Mathf.Max(0.001f, d.sy),
                                                  Mathf.Max(0.001f, d.sz));
            go.transform.rotation = Quaternion.Euler(0f, d.rotationY, 0f);
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterial = DefaultMaterial();
            return go;
        }

        // ------------------------------------------------------------------
        // Box mesh (24-vertex, per-face normals)
        // ------------------------------------------------------------------

        private static GameObject CreateBoxGameObject(string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = CreateBoxMesh(size);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = DefaultMaterial();
            go.transform.localPosition = center;
            return go;
        }

        public static Mesh CreateBoxMesh(Vector3 size)
        {
            float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;
            var verts = new Vector3[24];
            var norms = new Vector3[24];
            var uvs = new Vector2[24];
            var tris = new int[36];

            // +X
            verts[0] = new Vector3(hx, -hy, -hz); verts[1] = new Vector3(hx, hy, -hz);
            verts[2] = new Vector3(hx,  hy,  hz); verts[3] = new Vector3(hx, -hy,  hz);
            // -X
            verts[4] = new Vector3(-hx, -hy,  hz); verts[5] = new Vector3(-hx, hy,  hz);
            verts[6] = new Vector3(-hx,  hy, -hz); verts[7] = new Vector3(-hx, -hy, -hz);
            // +Y
            verts[8]  = new Vector3(-hx, hy, -hz); verts[9]  = new Vector3(-hx, hy,  hz);
            verts[10] = new Vector3( hx, hy,  hz); verts[11] = new Vector3( hx, hy, -hz);
            // -Y
            verts[12] = new Vector3(-hx, -hy,  hz); verts[13] = new Vector3(-hx, -hy, -hz);
            verts[14] = new Vector3( hx, -hy, -hz); verts[15] = new Vector3( hx, -hy,  hz);
            // +Z
            verts[16] = new Vector3( hx, -hy,  hz); verts[17] = new Vector3( hx, hy,  hz);
            verts[18] = new Vector3(-hx,  hy,  hz); verts[19] = new Vector3(-hx, -hy,  hz);
            // -Z
            verts[20] = new Vector3(-hx, -hy, -hz); verts[21] = new Vector3(-hx, hy, -hz);
            verts[22] = new Vector3( hx,  hy, -hz); verts[23] = new Vector3( hx, -hy, -hz);

            for (int i = 0; i < 4; i++)  norms[i]      = Vector3.right;
            for (int i = 4; i < 8; i++)  norms[i]      = Vector3.left;
            for (int i = 8; i < 12; i++) norms[i]      = Vector3.up;
            for (int i = 12; i < 16; i++) norms[i]     = Vector3.down;
            for (int i = 16; i < 20; i++) norms[i]     = Vector3.forward;
            for (int i = 20; i < 24; i++) norms[i]     = Vector3.back;

            for (int f = 0; f < 6; f++)
            {
                int v = f * 4;
                uvs[v]     = new Vector2(0, 0);
                uvs[v + 1] = new Vector2(0, 1);
                uvs[v + 2] = new Vector2(1, 1);
                uvs[v + 3] = new Vector2(1, 0);
                int ti = f * 6;
                tris[ti]     = v;
                tris[ti + 1] = v + 1;
                tris[ti + 2] = v + 2;
                tris[ti + 3] = v;
                tris[ti + 4] = v + 2;
                tris[ti + 5] = v + 3;
            }

            var mesh = new Mesh { name = "BoxMesh" };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        // ------------------------------------------------------------------
        // Ear-clipping polygon triangulation (simple polygons, supports concave)
        // ------------------------------------------------------------------

        private static List<int> EarClip(Vector2[] polygon)
        {
            var result = new List<int>();
            int n = polygon.Length;
            if (n < 3) return result;

            var indices = new List<int>(n);
            // Make sure we work in counter-clockwise order (positive shoelace area).
            float area = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector2 p = polygon[i];
                Vector2 q = polygon[(i + 1) % n];
                area += p.x * q.y - q.x * p.y;
            }
            bool clockwise = area < 0f;
            if (clockwise) for (int i = n - 1; i >= 0; i--) indices.Add(i);
            else for (int i = 0; i < n; i++) indices.Add(i);

            int safety = 2 * indices.Count * indices.Count;
            while (indices.Count > 2 && safety-- > 0)
            {
                bool foundEar = false;
                int m = indices.Count;
                for (int i = 0; i < m; i++)
                {
                    int ia = indices[(i + m - 1) % m];
                    int ib = indices[i];
                    int ic = indices[(i + 1) % m];
                    Vector2 a = polygon[ia];
                    Vector2 b = polygon[ib];
                    Vector2 c = polygon[ic];

                    float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (cross <= 0f) continue; // reflex or degenerate

                    bool containsOther = false;
                    for (int j = 0; j < m; j++)
                    {
                        int idx = indices[j];
                        if (idx == ia || idx == ib || idx == ic) continue;
                        if (PointInTriangle(polygon[idx], a, b, c))
                        {
                            containsOther = true;
                            break;
                        }
                    }
                    if (containsOther) continue;

                    result.Add(ia);
                    result.Add(ib);
                    result.Add(ic);
                    indices.RemoveAt(i);
                    foundEar = true;
                    break;
                }
                if (!foundEar) break; // malformed polygon
            }
            return result;
        }

        private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Sign(p, a, b);
            float d2 = Sign(p, b, c);
            float d3 = Sign(p, c, a);
            bool hasNeg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool hasPos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(hasNeg && hasPos);
        }

        private static float Sign(Vector2 p, Vector2 a, Vector2 b)
        {
            return (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
        }
    }
}
