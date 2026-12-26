using System;
using UnityEngine;
using UnityEditor;

namespace ReCam.EditorTools
{
    public static class PanelRenderChecks
    {
        public static void Run()
        {
            var skin=UnityEngine.Object.Instantiate(EditorGUIUtility.GetBuiltinSkin(EditorSkin.Game));
            var font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Arial"},14);
            var styles=new PanelStyles();
            try
            {
                var radio=skin.toggle;
                radio.fixedWidth=24;
                radio.fixedHeight=20;
                radio.wordWrap=true;
                var sample=new GUIContent("自动补偿光圈和快门，保留 ISO 增益");
                styles.Apply(skin,font);
                var check=skin.toggle;
                if (radio.fixedWidth!=24 || check.fixedWidth!=0 || check.fixedHeight!=0 ||
                    !check.stretchWidth || !check.wordWrap || check.clipping!=TextClipping.Clip ||
                    check.normal.background==check.onNormal.background || !check.normal.background ||
                    !check.onNormal.background || check.padding.left<check.border.left)
                    throw new Exception("Unsafe switch skin");
                float normal=check.CalcHeight(sample,410);
                float narrow=check.CalcHeight(sample,108);
                if (normal<22 || normal>38 || narrow<=normal) throw new Exception("Switch height "+normal+" -> "+narrow);
                foreach(var value in new[]{"HDR 高动态范围","保持视场切换    8–2000 mm","传感器噪点",
                    "物理景深   ·   覆盖滤镜景深","Dolby Vision 8.1    ·    自动生成 RPU"})
                {
                    var label=new GUIContent(value);
                    if(check.CalcSize(label).x>410 || check.CalcHeight(label,410)>38)
                        throw new Exception("Unexpected wrap: "+value);
                }
                Debug.Log("[ReCamTest] Panel switches: KSP 24px inherited width removed, CJK and narrow reflow passed");
            }
            finally
            {
                styles.Dispose();
                UnityEngine.Object.DestroyImmediate(skin);
                UnityEngine.Object.DestroyImmediate(font);
            }
        }
    }
}
