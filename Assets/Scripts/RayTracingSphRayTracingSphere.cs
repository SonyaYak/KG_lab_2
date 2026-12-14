using System.Collections.Generic;
using UnityEngine;

public class RayTracingSphere : MonoBehaviour
{
    public static readonly List<RayTracingSphere> All = new List<RayTracingSphere>();

    public float radius = 0.5f;
    public Color color = Color.red;
    [Range(0f, 1f)] public float albedo = 1f;
    [Range(0f, 1f)] public float specular = 0f;

    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void OnDrawGizmos()
    {
        Gizmos.color = color;
        Gizmos.DrawWireSphere(transform.position, radius * Mathf.Max(0.0001f, transform.lossyScale.x));
    }
}