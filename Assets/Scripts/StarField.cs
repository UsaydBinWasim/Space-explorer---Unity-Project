using UnityEngine;

// Makes a sky full of stars as one mesh of tiny triangles on a big sphere around the
// scene. One mesh means one draw call, which is cheap on the Quest.
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class StarField : MonoBehaviour
{
    public int star_count = 800;
    public float radius = 400.0f;
    public float star_size = 0.9f;
    public bool upper_half_only = false;
    public int seed = 3;

    void Awake()
    {
        Random.State old = Random.state;
        Random.InitState(seed);
        Vector3[] verts = new Vector3[star_count * 3];
        int[] tris = new int[star_count * 3];
        for (int i = 0; i < star_count; i++)
        {
            Vector3 dir = Random.onUnitSphere;
            if (upper_half_only)
            {
                dir.y = Mathf.Abs(dir.y) * 0.9f + 0.1f;
                dir.Normalize();
            }
            Vector3 center = dir * radius;
            Vector3 a = Vector3.Cross(dir, Vector3.up).normalized;
            if (a.sqrMagnitude < 0.01f)
            {
                a = Vector3.right;
            }
            Vector3 b = Vector3.Cross(dir, a);
            float s = star_size * Random.Range(0.5f, 1.5f);
            verts[i * 3 + 0] = center + a * s;
            verts[i * 3 + 1] = center + (-a * 0.5f + b * 0.87f) * s;
            verts[i * 3 + 2] = center + (-a * 0.5f - b * 0.87f) * s;
            // Both windings are not needed: the triangles face the centre.
            tris[i * 3 + 0] = i * 3 + 0;
            tris[i * 3 + 1] = i * 3 + 2;
            tris[i * 3 + 2] = i * 3 + 1;
        }
        Random.state = old;
        Mesh mesh = new Mesh();
        mesh.name = "stars";
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * radius * 2.5f);
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }
}
