# Abandoned vehicles: sources and stats

All six models were built procedurally in Blender 5.3 (headless Python) for this project. They are generic: no brand badges, logos or licence-plate text. Units are metres. The files are glTF binary (.glb) with textures embedded, exported Y-up. The nose faces +Z (glTF/Unity) and the origin is at the bottom centre of the footprint, with min Y = 0.

The bbox includes everything in the file: mirrors, the open van door, the plank leaning off the truck, and the bumper and tyre wires lying on the ground by the burned car.

| File | Tris | BBox X × Y × Z (m) | min Y | Materials |
|---|---|---|---|---|
| sedan_rust.glb | 6,538 | 1.864 × 1.412 × 4.641 | 0.000 | Body, Glass, Interior, Lights, Rim, Rust, Trim, Tyre |
| hatch_wheelless.glb | 5,300 | 2.032 × 1.425 × 3.920 | 0.000 | Body, Bricks, Glass, Interior, Lights, Rim, Rust, Trim, Tyre |
| sedan_burned.glb | 7,844 | 2.330 × 1.300 × 4.951 | 0.000 | Body, Glass, Interior, Rim, Rust, Trim |
| van_rust.glb | 7,396 | 2.818 × 1.968 × 5.140 | 0.000 | Body, Glass, Interior, Lights, Rim, Rust, Trim, Tyre |
| truck_cabover.glb | 9,102 | 2.772 × 2.477 × 7.901 | 0.000 | Body, Glass, Interior, Planks, Rim, Rust, Trim, Tyre |
| bus_dead.glb | 11,580 | 3.236 × 2.997 × 11.240 | 0.000 | Body, Glass, Interior, Lights, Rim, Rust, Trim, Tyre |

Mesh objects (each one has a single material, except the movable parts):
- Static parts are merged per material into objects named after the material: Body, Glass, Interior, Trim, Rust, Lights, Bricks, Planks.
- Wheels are separate objects: Tyre_FL/FR/RL/RR and Rim_FL/FR/RL/RR. On the truck and bus the rear duals are named `_RLo/_RLi/_RRo/_RRi`. The hatch uses Drum_FL/Drum_RL for the brake drums sitting on the bricks.
- Movable parts have their pivot at the hinge: `Bonnet` on the hatch, opened about 8°, and `Door` on the van (driver door), opened about 62°.

Materials:
- Body: per-vehicle 2048² atlas. The base colour is paint over rust, with a rust mask baked in from noise, sills, wheel arches, seams and drip streaks. Panel gaps are painted into the texture. Normal and ORM maps come with it.
- Glass: dirty, alpha BLEND.
- Lights: red lens, factor only.
- The other materials use tiling 1024² textures with world-scale box UVs.

## Licences / sources

- Geometry: built in Blender for this project. No third-party models were used.
- Textures: generated for this project by `make_textures.py` (numpy compositing), using these CC0 sources:
  - Poly Haven `rust_coarse_01`, CC0. https://polyhaven.com/a/rust_coarse_01 (Dimitrios Savva, Rico Cilliers; rust colour, normal, roughness)
  - Poly Haven `rusty_metal_02`, CC0. https://polyhaven.com/a/rusty_metal_02 (Rob Tuytel; rust-speckle mask)
  - Poly Haven `green_metal_rust`, CC0. https://polyhaven.com/a/green_metal_rust (Rob Tuytel; paint grime/streak detail, normal)
  - Poly Haven `burned_ground_01`, CC0. https://polyhaven.com/a/burned_ground_01 (Rob Tuytel; char detail for sedan_burned)
  - Poly Haven `weathered_planks`, CC0. https://polyhaven.com/a/weathered_planks (Dario Barresi, Dimitrios Savva; Planks; local copy in ../PolyHaven/)
- Tyre, Interior, Glass and Bricks textures were generated procedurally (noise and patterns), with rust_coarse_01 used as detail. No external source beyond the CC0 sets above.
- Poly Haven assets are CC0, so attribution is optional. The authors are listed above.

## Unused candidates
- Poly Haven has no suitable whole-vehicle CC0 model. The only car is `covered_car`, which is under a dust cover, so all vehicles were modelled procedurally.
