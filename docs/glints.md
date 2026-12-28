# Highlight starbursts

In **Lens**, choose 4, 6, 8, 10 or 12 rays or match the aperture automatically. **Starbursts on bright objects** adds diffraction to isolated lights on the primary camera in external flight and at the Space Center. It is inactive in the VAB and SPH editors, map, IVA, tracking station and main menu. Turn the highlight effect off or set its intensity to zero to compare the same shot without it. [Sun optics](optics.md) handles the primary star separately.

Start at threshold 1.5 and intensity 1. Raising the linear HDR threshold selects brighter objects. LDR maps this to near-white, about 0.93 by default. Intensity goes up to 3. Bloom, exposure and tone mapping affect the final appearance because glints precede grading.

## How lights are selected

A highlight must have support from neighboring pixels and appear in two consecutive live frames. A light can cross a grid boundary. ReCam uses the lower of the two peak values to limit sudden flashes and stops drawing the rays as soon as the light disappears. A camera change, missed frame, new threshold, format change between HDR and LDR or resolution change restarts confirmation. Extra high-resolution screenshot projections use spatial checks alone and leave live history untouched.

The detector rejects single hot pixels, broad reflections and elongated bright strips. It excludes the Sun and the estimated exhaust of firing engines on the active vessel, even in vacuum or with heat distortion off. The exhaust estimate groups nozzles by thrust. It can miss widely separated plumes or cover a nearby lamp. It does not change the underlying emission, bloom or solar flare.

## Rendering cost

1. A 32 × 18 candidate texture samples 8 × 8 positions per cell for 36,864 luminance reads. Above-threshold cells with enough local contrast get up to nine refinement samples, four adjacent pixels, eight outer samples and nine previous candidates. Position, response and peak stay on the device.
2. Each cell submits a quad. The vertex shader rejects empty and duplicate candidates. Active vertices read neighbours and source color. Surviving quads blend additively into a linear half-float target about one third of the width and height. Grading reuses its final composite.

No runtime CPU readback is required. The second candidate texture adds 4.5 KiB. The three targets use about 7.04 MiB at 4K before driver alignment. They are reused and released when disabled. Very small, fast-moving or clustered lights can still disappear between samples.

Editor tests check single-frame flashes, hot pixels, bright strips, steady lamps, plume and Sun exclusion, history resets, screenshots, position, threshold, intensity and ray count. In-game cost varies with resolution, light distribution and other mods.
