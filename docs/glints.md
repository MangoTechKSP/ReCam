# Highlight starbursts

In **Lens**, choose 4, 6, 8, 10 or 12 rays or match the aperture automatically. Off or zero intensity skips the effect. [Sun optics](optics.md) handles the primary star separately and excludes a region around it.

Start at threshold 1.5 and intensity 1. Raising the linear HDR threshold selects brighter objects. LDR maps this to near-white, about 0.93 by default. Intensity goes up to 3. Bloom, exposure and tone mapping affect the final appearance because glints precede grading.

## Rendering cost

1. A 32 × 18 candidate texture samples 8 × 8 positions per cell for 36,864 luminance reads. Above-threshold cells with enough local contrast get nine refinement samples and eight neighbour checks, giving at most 46,656 reads. Position, response and peak stay on the device.
2. Each cell submits a quad. The vertex shader rejects empty and duplicate candidates. Active vertices read neighbours and source color. Surviving quads blend additively into a linear half-float target about one third of the width and height. Grading reuses its final composite.

No runtime CPU readback is required. Both targets are reused until resize and released when disabled. Together they use about 7.04 MiB at 4K before driver alignment. Tiny lights and clusters may flicker or disappear. Broad highlights are rejected, but other stars, emissive materials and mod effects may trigger glints.

Editor tests read back isolated and broad highlights to check position, threshold, intensity, ray count and sun exclusion. In-game cost varies with resolution, light distribution and other mods.
