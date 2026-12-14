using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Camera))]
public class RayTracingRenderer : MonoBehaviour
{
    [Header("Ресурсы")]
    public ComputeShader raytracingShader;
    public Texture2D skyboxTexture;

    [Header("Освещение")]
    public Light sun;
    public Color lightColor = Color.white;
    [Range(0f, 5f)] public float lightIntensity = 1f;
    [Range(0f, 0.3f)] public float ambient = 0.03f;

    [Header("Небо и отражения")]
    [Range(0.1f, 3f)] public float skyExposure = 1f;
    [Range(0, 8)] public int maxBounces = 5;

    struct SphereGPU
    {
        public Vector4 centerRadius;
        public Vector4 colorAlbedo;
        public Vector4 params4;
    }

    struct TriangleGPU
    {
        public Vector4 p0, p1, p2, colorAlbedo, params4;
    }

    int _kernel;
    RenderTexture _target;
    ComputeBuffer _sphereBuffer;
    ComputeBuffer _triBuffer;

    readonly List<SphereGPU> _spheres = new List<SphereGPU>();
    readonly List<TriangleGPU> _triangles = new List<TriangleGPU>();

    void OnEnable()
    {
        if (raytracingShader == null) { enabled = false; return; }
        _kernel = raytracingShader.FindKernel("CSMain");
    }

    void OnDisable()
    {
        _sphereBuffer?.Release(); _sphereBuffer = null;
        _triBuffer?.Release(); _triBuffer = null;
        if (_target != null) { _target.Release(); _target = null; }
    }

    void BuildScene()
    {
        _spheres.Clear();
        _triangles.Clear();

        foreach (var s in RayTracingSphere.All)
        {
            if (s == null || !s.isActiveAndEnabled) continue;

            Vector3 p = s.transform.position;
            float r = s.radius * Mathf.Max(0.0001f, s.transform.lossyScale.x);

            SphereGPU g;
            g.centerRadius = new Vector4(p.x, p.y, p.z, r);
            g.colorAlbedo = new Vector4(s.color.r, s.color.g, s.color.b, s.albedo);
            g.params4 = new Vector4(s.specular, 0, 0, 0);
            _spheres.Add(g);
        }

        if (_spheres.Count == 0)
        {
            SphereGPU dummy;
            dummy.centerRadius = new Vector4(0, -100000, 0, 0);
            dummy.colorAlbedo = Vector4.zero;
            dummy.params4 = Vector4.zero;
            _spheres.Add(dummy);
        }

        foreach (var m in FindObjectsOfType<RayTracingMesh>())
        {
            if (!m.isActiveAndEnabled) continue;

            var mf = m.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;

            Mesh mesh = mf.sharedMesh;
            Vector3[] verts = mesh.vertices;
            int[] indices = mesh.triangles;
            Transform tr = mf.transform;

            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                Vector3 a = tr.TransformPoint(verts[indices[i + 0]]);
                Vector3 b = tr.TransformPoint(verts[indices[i + 1]]);
                Vector3 c = tr.TransformPoint(verts[indices[i + 2]]);

                TriangleGPU t;
                t.p0 = new Vector4(a.x, a.y, a.z, 0);
                t.p1 = new Vector4(b.x, b.y, b.z, 0);
                t.p2 = new Vector4(c.x, c.y, c.z, 0);
                t.colorAlbedo = new Vector4(m.color.r, m.color.g, m.color.b, m.albedo);
                t.params4 = new Vector4(m.specular, 0, 0, 0);
                _triangles.Add(t);
            }
        }

        if (_triangles.Count == 0)
        {
            TriangleGPU dummy;
            dummy.p0 = dummy.p1 = dummy.p2 = Vector4.zero;
            dummy.colorAlbedo = dummy.params4 = Vector4.zero;
            _triangles.Add(dummy);
        }
    }

    void UploadScene()
    {
        if (_sphereBuffer == null || _sphereBuffer.count != _spheres.Count)
        {
            _sphereBuffer?.Release();
            _sphereBuffer = new ComputeBuffer(_spheres.Count, 48);   // 3 * 16 байт
        }
        _sphereBuffer.SetData(_spheres);

        if (_triBuffer == null || _triBuffer.count != _triangles.Count)
        {
            _triBuffer?.Release();
            _triBuffer = new ComputeBuffer(_triangles.Count, 80);    // 5 * 16 байт
        }
        _triBuffer.SetData(_triangles);
    }

    void EnsureTarget()
    {
        if (_target == null || _target.width != Screen.width || _target.height != Screen.height)
        {
            if (_target != null) _target.Release();

            _target = new RenderTexture(Screen.width, Screen.height, 0,
                                        RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            _target.enableRandomWrite = true;
            _target.filterMode = FilterMode.Point;
            _target.Create();
        }
    }

    void OnRenderImage(RenderTexture src, RenderTexture dst)
    {
        if (raytracingShader == null || skyboxTexture == null)
        {
            Graphics.Blit(src, dst);
            return;
        }

        BuildScene();
        UploadScene();
        EnsureTarget();

        Camera cam = GetComponent<Camera>();

        Matrix4x4 proj = GL.GetGPUProjectionMatrix(cam.projectionMatrix, false);
        Matrix4x4 projInv = proj.inverse;

        raytracingShader.SetMatrix("_CameraToWorld", cam.cameraToWorldMatrix);
        raytracingShader.SetMatrix("_ProjectionInverse", projInv);

        Vector3 lightDir = sun != null ? -sun.transform.forward : new Vector3(0.3f, 1f, 0.2f);

        raytracingShader.SetVector("_LightDirection", lightDir.normalized);
        raytracingShader.SetVector("_LightColor", lightColor);
        raytracingShader.SetFloat("_LightIntensity", lightIntensity);
        raytracingShader.SetFloat("_Ambient", ambient);
        raytracingShader.SetFloat("_SkyExposure", skyExposure);
        raytracingShader.SetInt("_MaxBounces", maxBounces);

        raytracingShader.SetInt("_Width", _target.width);
        raytracingShader.SetInt("_Height", _target.height);
        raytracingShader.SetInt("_SphereCount", _spheres.Count);
        raytracingShader.SetInt("_TriangleCount", _triangles.Count);

        raytracingShader.SetBuffer(_kernel, "_Spheres", _sphereBuffer);
        raytracingShader.SetBuffer(_kernel, "_Triangles", _triBuffer);
        raytracingShader.SetTexture(_kernel, "_SkyboxTex", skyboxTexture);
        raytracingShader.SetTexture(_kernel, "Result", _target);

        int gx = Mathf.CeilToInt(_target.width / 8f);
        int gy = Mathf.CeilToInt(_target.height / 8f);
        raytracingShader.Dispatch(_kernel, gx, gy, 1);

        Graphics.Blit(_target, dst);
    }
}