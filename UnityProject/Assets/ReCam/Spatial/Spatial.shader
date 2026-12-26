Shader "Hidden/ReCam/Spatial"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        #include "ReCamSpatial.cginc"
        #include "ReCamAA.cginc"
        ENDCG
        Pass
        {
            Name "Obscurance"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragObscurance
            ENDCG
        }
        Pass
        {
            Name "ApplyObscurance"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragApplyObscurance
            ENDCG
        }
        Pass
        {
            Name "Reflection"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragReflection
            ENDCG
        }
        Pass
        {
            Name "ApplyReflection"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragApplyReflection
            ENDCG
        }
        Pass
        {
            Name "Lens"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragLens
            ENDCG
        }
        Pass
        {
            Name "Shutter"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragShutter
            ENDCG
        }
        Pass
        {
            Name "Fast"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragFast
            ENDCG
        }
        Pass
        {
            Name "Edges"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragEdges
            ENDCG
        }
        Pass
        {
            Name "Weights"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragWeights
            ENDCG
        }
        Pass
        {
            Name "Neighbours"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragNeighbours
            ENDCG
        }
        Pass
        {
            Name "Temporal"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragTemporal
            ENDCG
        }
        Pass
        {
            Name "Smoothness"
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment fragSmoothness
            ENDCG
        }
    }
    FallBack Off
}
