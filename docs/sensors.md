# Sensors and noise

Select the sensor name under **Camera simulation → Lens**. Format affects framing, depth of field, focus trim, heat shimmer and diffraction scale. Noise can be disabled independently. Filters alone ignore these settings.

## Sensor formats

These are representative model values. KSP fixes the selected width and derives height from the window aspect ratio. Multiply physical focal length by 36 divided by gate width in millimetres for horizontal equivalence.

| Format | Nominal size (mm) | Pitch (µm) | Full well (electrons) | RMS read noise (electrons) |
| --- | --- | --- | --- | --- |
| Full frame | 36 × 24 | 6 | 65000 | 2 |
| APS-C | 23.5 × 15.7 | 3.9 | 34000 | 2 |
| M4/3 | 17.3 × 13 | 3.34 | 24500 | 1.9 |
| 1″ | 13.2 × 8.8 | 2.4 | 14500 | 1.7 |
| Phone 1/1.3″ | 9.6 × 7.2 | 1.2 | 5400 | 1.45 |
| Phone 1/2.55″ | 5.64 × 4.23 | 1.4 | 4200 | 1.8 |
| Medium format | 43.8 × 32.9 | 5.3 | 72000 | 2 |
| Cooled astronomy APS-C | 23.5 × 15.7 | 3.76 | 50000 | 1.3 |

Keeping field of view converts the current manual lens within 8–2000 mm. A 100 mm full-frame lens becomes about 26.67 mm on the 1/1.3″ phone sensor. External controllers and live paths retain control. See [CameraApi](camera-api.md).

![Full frame, APS-C, M4/3 and one-inch gates from the same position at 16 mm](SensorGates.png)

## Comparing noise

1. Enable sensor noise. Strength 1 uses the preset, zero skips the calculation. A color ratio of zero shares a random value across channels and 1 makes them independent. Disable filter grain for comparisons.
2. Compare a fixed gray patch at equal output brightness. Higher ISO requires fewer electrons at that brightness, increasing relative noise. Shorten the manual shutter to compensate for gain. Avoid clipped highlights.
3. Try APS-C at ISO 6400 with a 30-second dark-current timer and toggle cooling. Ordinary sensors assume 25°C uncooled. Astronomy mode always cools. Choose −40 to +15°C, default −15°C. The model omits ambient and cooling dynamics.
4. A dark-current timer of zero follows shutter time. An override up to 300 seconds affects thermal noise only, without accumulating frames or creating star trails. Short daytime exposures show little thermal noise. Cooling retains photon and read noise.

Reshoots use global sensor, ISO, aperture and shutter settings. Changing format with a preserved field of view changes the manual focal length. Save a key to record that change. Live noise updates per frame. Reshoots seed noise by clip time for repeatable output.

## Model and verification

Photoelectrons equal scene-linear brightness times relative light times full well. Halving aperture diameter quarters the signal and roughly doubles relative shot noise. Restoring brightness at the same shutter multiplies output read noise by four. ISO and EV affect gain only.

The lens shader combines read and dark-current shot noise by variance in linear space. It assumes a corrected black level and halves dark current roughly every 6°C of cooling. Random samples need no readback or history. Each output pixel represents one photosite. The model omits Bayer sampling, electronic saturation, binning, phone frame stacking and individual device variation.

Unity writes `build/SensorChecks.tsv`. An earlier APS-C dark-frame test at ISO 6400 and 30 seconds measured green-channel linear standard deviation falling from 0.003652 to 0.002201. Zero clipping affects those numbers. Other brightness levels will differ.

![ISO, format and cooling comparison](SensorViews.png)

See [Hamamatsu on dark noise](https://camera.hamamatsu.com/eu/en/learn/technical_information/thechnical_guide/dark_noise.html), the [ZWO ASI2600 manual](https://i.zwoastro.com/wp-content/uploads/2024/07/3d6d8c03e5a8f79c22098e78edcfe5a3.pdf) and [ZWO cooling notes](https://www.zwoastro.com/product/new-asi2600mm-mc-pro/).
