// Plant Forge · сборщик ядра → Mesh Unity (вершины одним буфером, два сабмеша)
using UnityEngine;
using UnityEngine.Rendering;

namespace PlantForge
{
    public static class PlantMesh
    {
        static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord7, VertexAttributeFormat.Float32, 4),
        };
        // плавный рост: второй поток — та же сетка в возрасте «сейчас» (шейдер ведёт её к форме «на вырост»)
        static readonly VertexAttributeDescriptor[] LayoutMorph =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord4, VertexAttributeFormat.Float32, 4, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord5, VertexAttributeFormat.Float32, 4, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord6, VertexAttributeFormat.Float32, 4, 1),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord7, VertexAttributeFormat.Float32, 4),
        };
        /// <summary>Вершина второго потока: положение «сейчас» (w = 2 — данные есть), нормаль и первый размер,
        /// u, рычаг ветра, трепет и второй размер (карточка: полуширина/полувысота, плод: радиус/высота, лента: радиус).</summary>
        struct MorphVertex { public float px, py, pz, flag, nx, ny, nz, s0, u, fb, ff, s1; }

        const MeshUpdateFlags Fast = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers;
        static int[] idx = new int[1 << 14];
        static MorphVertex[] morph = new MorphVertex[1 << 12];

        /// <summary>Залить собранную геометрию в меш. Сабмеш 0 — растение, 1 — плоды-импостеры.</summary>
        public static void Apply(MeshBuilder B, Mesh mesh)
        {
            mesh.Clear();
            int vc = B.vc;
            if (vc == 0) { mesh.subMeshCount = 2; return; }
            mesh.SetVertexBufferParams(vc, Layout);
            mesh.SetVertexBufferData(B.verts, 0, 0, vc, 0, Fast);
            Indices(B, mesh, Bounds(B));
        }

        /// <summary>Меш плавного роста: форма «на вырост» (B) и та же сетка «сейчас» (A) вторым потоком.</summary>
        public static void ApplyMorph(MeshBuilder B, MeshBuilder A, Mesh mesh)
        {
            mesh.Clear();
            int vc = B.vc;
            if (vc == 0) { mesh.subMeshCount = 2; return; }
            if (morph.Length < vc) morph = new MorphVertex[Mathf.NextPowerOfTwo(vc)];
            var va = A.verts;
            for (int i = 0; i < vc; i++)
            {
                ref var a = ref va[i];
                ref var m = ref morph[i];
                m.px = a.px; m.py = a.py; m.pz = a.pz; m.flag = 2;
                m.nx = a.nx; m.ny = a.ny; m.nz = a.nz;
                m.u = a.u; m.fb = a.fb; m.ff = a.ff;
                m.s0 = a.s0;
                m.s1 = a.kind == Kind.SPRITE ? a.s2 : a.kind == Kind.IMPOSTOR ? a.s1 : 0;
            }
            mesh.SetVertexBufferParams(vc, LayoutMorph);
            mesh.SetVertexBufferData(B.verts, 0, 0, vc, 0, Fast);
            mesh.SetVertexBufferData(morph, 0, 0, vc, 1, Fast);
            var b = Bounds(B);
            if (A.HasBounds) b.Encapsulate(Bounds(A));
            Indices(B, mesh, b);
        }

        static void Indices(MeshBuilder B, Mesh mesh, Bounds b)
        {
            int vc = B.vc, n0 = B.indices.Count, n1 = B.indicesImp.Count;
            if (idx.Length < n0 + n1) idx = new int[Mathf.NextPowerOfTwo(n0 + n1)];
            B.indices.CopyTo(idx, 0);
            B.indicesImp.CopyTo(idx, n0);
            mesh.SetIndexBufferParams(n0 + n1, IndexFormat.UInt32);
            mesh.SetIndexBufferData(idx, 0, 0, n0 + n1, Fast);
            mesh.subMeshCount = 2;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, n0) { bounds = b, vertexCount = vc }, Fast);
            mesh.SetSubMesh(1, new SubMeshDescriptor(n0, n1) { bounds = b, vertexCount = vc }, Fast);
            mesh.bounds = b;
        }

        /// <summary>Границы с запасом на ветер и развороты карточек.</summary>
        public static Bounds Bounds(MeshBuilder B)
        {
            if (!B.HasBounds) return new Bounds(Vector3.zero, Vector3.one * 0.1f);
            var min = new Vector3((float)B.min.x, (float)B.min.y, (float)B.min.z);
            var max = new Vector3((float)B.max.x, (float)B.max.y, (float)B.max.z);
            var b = new Bounds((min + max) * 0.5f, max - min);
            b.Expand(Mathf.Max(0.02f, b.size.magnitude * 0.06f));
            return b;
        }
    }
}
