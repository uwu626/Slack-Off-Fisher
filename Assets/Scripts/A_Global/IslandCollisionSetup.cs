// A7 IslandCollisionSetup【暫定】
// 把低面數碰撞模型 (SOF_island_collision) 變成看不見的 Mesh Collider。
// 用法：把這支腳本加到場景裡的 SOF_island_collision 物件上，
//       加上去的那一刻就會自動建好 Mesh Collider 並關掉顯示，記得存場景。
// 之後若重新匯入模型，可在元件右上角 ⋮ 選 "Setup Colliders Now" 重建。

using UnityEngine;

[DisallowMultipleComponent]
public class IslandCollisionSetup : MonoBehaviour
{
    [Tooltip("勾選：碰撞模型不顯示，只留碰撞")]
    public bool hideRenderer = true;

    // 在 Editor 加入元件時自動執行，碰撞箱會存進場景（Quest 打包時才會預先烘焙）
    void Reset() => Setup();

    // 保險：執行時若還沒建，再補建一次
    void Awake() => Setup();

    [ContextMenu("Setup Colliders Now")]
    public void Setup()
    {
        foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;

            var mc = mf.GetComponent<MeshCollider>();
            if (mc == null) mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = false;

            if (hideRenderer && mf.TryGetComponent(out MeshRenderer r))
                r.enabled = false;
        }
    }
}
