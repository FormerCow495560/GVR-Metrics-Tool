using System;
using System.Collections.Generic;
using UnityEngine;

namespace GVRMetrics
{
    /// <summary>
    /// Approximates the render statistics for the VR view itself. Unity's
    /// ProfilerRecorder counters are unavailable in non-development players
    /// and, when they do work, report every camera and shadow pass. Summing
    /// the renderers that intersect the XR camera frustum gives numbers that
    /// track what the headset actually renders.
    /// </summary>
    internal sealed class RenderStatsSampler
    {
        private struct MeshInfo
        {
            public int SubMeshes;
            public long Triangles;
        }

        private readonly Dictionary<int, MeshInfo> _meshInfo = new Dictionary<int, MeshInfo>(512);
        private readonly Plane[] _planes = new Plane[6];
        private readonly HashSet<int> _materials = new HashSet<int>();
        private readonly HashSet<long> _batches = new HashSet<long>();

        private Renderer[] _renderers = new Renderer[0];
        private float _nextScan = -1f;
        private float _nextRendererRefresh = -1f;

        public long DrawCalls { get; private set; } = -1L;
        public long Batches { get; private set; } = -1L;
        public long SetPassCalls { get; private set; } = -1L;
        public long Triangles { get; private set; } = -1L;

        public void Update(Camera camera, bool force)
        {
            float now = Time.realtimeSinceStartup;
            if (!force && now < _nextScan)
            {
                return;
            }
            _nextScan = now + 0.5f;

            if (camera == null)
            {
                Clear();
                return;
            }

            try
            {
                if (force || now >= _nextRendererRefresh)
                {
                    _nextRendererRefresh = now + 10f;
                    _renderers = UnityEngine.Object.FindObjectsOfType<Renderer>();
                }

                GeometryUtility.CalculateFrustumPlanes(camera, _planes);
                int cullingMask = camera.cullingMask;
                int drawCalls = 0;
                long triangles = 0L;
                _materials.Clear();
                _batches.Clear();

                for (int i = 0; i < _renderers.Length; i++)
                {
                    Renderer renderer = _renderers[i];
                    if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    int layerBit = 1 << renderer.gameObject.layer;
                    if ((cullingMask & layerBit) == 0)
                    {
                        continue;
                    }

                    try
                    {
                        if (renderer.forceRenderingOff)
                        {
                            continue;
                        }
                    }
                    catch
                    {
                        // Older Unity versions do not expose forceRenderingOff.
                    }

                    Bounds bounds;
                    try
                    {
                        bounds = renderer.bounds;
                    }
                    catch
                    {
                        continue;
                    }

                    if (!GeometryUtility.TestPlanesAABB(_planes, bounds))
                    {
                        continue;
                    }

                    Mesh mesh = GetMesh(renderer);
                    Material[] materials = null;
                    try
                    {
                        materials = renderer.sharedMaterials;
                    }
                    catch
                    {
                        // Some renderers throw while their mesh is rebuilding.
                    }

                    if (mesh != null)
                    {
                        MeshInfo info = GetMeshInfo(mesh);
                        int subMeshes = info.SubMeshes;
                        drawCalls += subMeshes;
                        triangles += info.Triangles;

                        int meshId = mesh.GetInstanceID();
                        for (int s = 0; s < subMeshes; s++)
                        {
                            Material material = materials != null && materials.Length > 0
                                ? materials[Mathf.Min(s, materials.Length - 1)]
                                : null;
                            int materialId = material != null ? material.GetInstanceID() : renderer.GetInstanceID();
                            _materials.Add(materialId);
                            _batches.Add(BatchKey(materialId, meshId, s));
                        }
                    }
                    else
                    {
                        // Sprite, particle, line and trail renderers still cost
                        // a draw call. Only sprites have a reliable triangle
                        // count (one quad).
                        drawCalls++;
                        Material material = null;
                        try
                        {
                            material = renderer.sharedMaterial;
                        }
                        catch
                        {
                            // ignored
                        }
                        int materialId = material != null ? material.GetInstanceID() : renderer.GetInstanceID();
                        _materials.Add(materialId);
                        _batches.Add(BatchKey(materialId, renderer.GetInstanceID(), 0));

                        if (renderer is SpriteRenderer)
                        {
                            triangles += 2L;
                        }
                    }
                }

                DrawCalls = drawCalls;
                // Estimate batches from unique material/mesh/submesh groups.
                // Static and GPU instancing collapse matching renderers, so
                // this sits below the raw submesh count.
                Batches = _batches.Count;
                SetPassCalls = _materials.Count;
                Triangles = triangles;
            }
            catch
            {
                Clear();
            }
        }

        private static Mesh GetMesh(Renderer renderer)
        {
            try
            {
                SkinnedMeshRenderer skinned = renderer as SkinnedMeshRenderer;
                if (skinned != null)
                {
                    return skinned.sharedMesh;
                }

                MeshRenderer meshRenderer = renderer as MeshRenderer;
                if (meshRenderer != null)
                {
                    MeshFilter filter = meshRenderer.GetComponent<MeshFilter>();
                    return filter != null ? filter.sharedMesh : null;
                }
            }
            catch
            {
                // Mesh access can fail while an asset is unloading.
            }

            return null;
        }

        private MeshInfo GetMeshInfo(Mesh mesh)
        {
            MeshInfo info;
            int key = mesh.GetInstanceID();
            if (_meshInfo.TryGetValue(key, out info))
            {
                return info;
            }

            info.SubMeshes = Mathf.Max(1, mesh.subMeshCount);
            try
            {
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    MeshTopology topology = mesh.GetTopology(sub);
                    long indices = mesh.GetIndexCount(sub);
                    if (indices <= 0L)
                    {
                        if (sub == 0)
                        {
                            // Non-indexed mesh.
                            long vertices = mesh.vertexCount;
                            info.Triangles += TopologyToTriangles(topology, vertices);
                        }
                        continue;
                    }

                    info.Triangles += TopologyToTriangles(topology, indices);
                }
            }
            catch
            {
                info.Triangles = 0L;
            }

            if (_meshInfo.Count > 4096)
            {
                _meshInfo.Clear();
            }
            _meshInfo[key] = info;
            return info;
        }

        private static long TopologyToTriangles(MeshTopology topology, long elementCount)
        {
            switch (topology)
            {
                case MeshTopology.Triangles:
                    return elementCount / 3L;
                case MeshTopology.Quads:
                    return (elementCount / 4L) * 2L;
                default:
                    return 0L;
            }
        }

        private static long BatchKey(int materialId, int meshId, int submesh)
        {
            unchecked
            {
                long key = (long)(uint)materialId << 32;
                key ^= (long)(uint)meshId << 8;
                key ^= (uint)submesh;
                return key;
            }
        }

        private void Clear()
        {
            DrawCalls = -1L;
            Batches = -1L;
            SetPassCalls = -1L;
            Triangles = -1L;
        }
    }
}
