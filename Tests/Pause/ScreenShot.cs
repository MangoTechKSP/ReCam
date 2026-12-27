using UnityEngine;

// The fixture provides KSP's cached field and delegates capture to real Unity.
public sealed class ScreenShot : MonoBehaviour
{
    public int superSize;
    public int MaxWidth, MaxHeight, LastWidth;
    public int Renders, MaxPerFrame, Frame=-1, Current;
    readonly System.Collections.Generic.HashSet<Vector2> offsets=new System.Collections.Generic.HashSet<Vector2>();
    public int MaxOffsets;

    void OnRenderImage(RenderTexture source,RenderTexture destination)
    {
        LastWidth=source.width;
        Renders++;
        if(Frame!=Time.frameCount) { Frame=Time.frameCount; Current=0; offsets.Clear(); }
        MaxPerFrame=Mathf.Max(MaxPerFrame,++Current);
        var projection=GetComponent<Camera>().projectionMatrix;
        offsets.Add(new Vector2(projection.m02,projection.m12));
        MaxOffsets=Mathf.Max(MaxOffsets,offsets.Count);
        MaxWidth=Mathf.Max(MaxWidth,source.width);
        MaxHeight=Mathf.Max(MaxHeight,source.height);
        Graphics.Blit(source,destination);
    }
}
