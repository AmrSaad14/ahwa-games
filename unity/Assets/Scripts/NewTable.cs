// The table's top in the new look: one inlaid wooden top filling the screen under the board, and for dominoes the
// green mat in its inlaid frame. (The café around isn't drawn during a game: the top covers the whole view.)
using UnityEngine;

public static class NewTable
{
    static GameObject top, mat, cloth; static string clothId;

    static GameObject Sheet(string name, Texture2D tex, float smooth, float y)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = name; Object.Destroy(go.GetComponent<Collider>());
        tex.wrapMode = TextureWrapMode.Clamp; tex.anisoLevel = 4;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = Art.Mat(Color.white, smooth, 0, tex);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.transform.position = Vector3.up * y;
        go.SetActive(false);
        return go;
    }

    static void Build()
    {
        if (top != null) return;
        var t = Ui.New("table"); if (t == null) return;
        top = Sheet("New table", t, 0.2f, 0f);
        mat = Sheet("Mat", Ui.New("domino"), 0.08f, 0.012f);
    }

    /// The top as big as the view, its middle under the camera's aim.
    public static void Fit(Vector3 aim, float size, Vector3 front)
    {
        Build(); if (top == null) return;
        top.transform.position = new Vector3(aim.x, 0f, aim.z);
        top.transform.rotation = Quaternion.LookRotation(-front, Vector3.up) * Quaternion.Euler(90, 0, 0);
        top.transform.localScale = new Vector3(size, size, 1);
    }

    public static void Show(bool on) { Build(); if (top != null) top.SetActive(on); if (!on) ShowMat(false, null, Vector3.forward); }

    /// The dominoes' mat: green baize by default; another cloth of yours lies inside the same inlaid frame.
    public static void ShowMat(bool on, string felt, Vector3 front)
    {
        Build(); if (mat == null) return;
        mat.SetActive(on);
        if (!on) { if (cloth != null) cloth.SetActive(false); return; }
        var rot = Quaternion.LookRotation(-front, Vector3.up) * Quaternion.Euler(90, 0, 0);
        mat.transform.rotation = rot;
        mat.transform.localScale = new Vector3(DominoTable.MatX * 2, DominoTable.MatZ * 2, 1);
        bool own = !string.IsNullOrEmpty(felt) && felt != "felt_wood" && felt != "felt_green";
        if (own && (cloth == null || clothId != felt))
        {
            if (cloth != null) Object.Destroy(cloth);
            clothId = felt;
            cloth = Sheet("Cloth", Look.FeltTexture(felt), felt == "felt_marble" ? 0.32f : 0.04f, 0.016f);
        }
        if (cloth != null)
        {
            cloth.SetActive(own);
            cloth.transform.rotation = rot;
            cloth.transform.localScale = new Vector3(DominoTable.FieldX * 2, DominoTable.FieldZ * 2, 1);
        }
    }
}
