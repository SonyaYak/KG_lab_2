using UnityEngine;

[RequireComponent(typeof(MeshFilter))]
public class RayTracingMesh : MonoBehaviour
{
    public Color color = Color.white;
    [Range(0f, 1f)] public float albedo = 0.8f;
    [Range(0f, 1f)] public float specular = 0.1f;
}