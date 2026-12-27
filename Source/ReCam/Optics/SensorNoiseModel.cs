using UnityEngine;

namespace ReCam
{
    // Convert output-linear signal to variance. Dark current contributes shot variance
    // after subtraction of the black-level mean. One display sample represents one photosite.
    internal static class SensorNoiseModel
    {
        static readonly int Variance=Shader.PropertyToID("_SensorVariance");
        static readonly int Seed=Shader.PropertyToID("_SensorSeed");

        internal static void Bind(Material material,CameraSettings settings,int seed,float linearGain)
        {
            bool active=settings.Noisy;
            if(active!=material.IsKeywordEnabled("RECAM_SENSOR"))
            {
                if(active) material.EnableKeyword("RECAM_SENSOR");
                else material.DisableKeyword("RECAM_SENSOR");
            }
            if(!active) return;
            // Extra gain to hold brightness at a smaller aperture also amplifies noise.
            float perElectron=settings.OutputPerElectron(linearGain);
            float variance=perElectron*settings.NoiseStrength*settings.NoiseStrength;
            float readDark=settings.ReadVariance;
            float colour=settings.ChromaNoise;
            material.SetVector(Variance,new Vector4(variance,variance*perElectron*readDark,
                Mathf.Sqrt(1-colour*colour),colour));
            material.SetVector(Seed,new Vector4(seed&0xffffff,0,0,0));
        }
    }
}
