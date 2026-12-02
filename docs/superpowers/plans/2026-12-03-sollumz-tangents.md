# Sollumz tangent calculation implementation plan

**Goal:** Calculate converted prop tangents with MikkTSpace, using the same input convention as Sollumz, without requiring Blender.

**Architecture:** Use the managed MikkTSpaceSharp port inside the WPF application. Read positions, preserved normals and Blender-oriented UV0 (`v = 1 - storedV`). Collect per-corner tangent/sign results and split a source vertex only when its corner results differ. Preserve every other vertex attribute and triangle order. Geometry limits must fail explicitly rather than overflow ushort indices.

**Scope:** Prop Converter geometry rewriting and the existing hair-to-eye shader repair during Build. Do not recalculate every already-native prop during ordinary builds. Do not recompute normals or modify texture images. Exact binary equality with Blender is not promised because input normals/topology can differ.

**Tech stack:** .NET 10 WPF, CodeWalker, SharpDX, MikkTSpaceSharp (pinned package).

## Steps

- [x] Add regression tests through the real converter for UV-directed tangents, mirrored UV handedness and shared-vertex splits; run them and confirm failures.
- [x] Add a dedicated tangent calculator, package reference and converter integration. Handle degenerate/missing UVs, invalid indices and vertex limits explicitly.
- [x] Run the full test suite. Compare both sample glasses with gen8 by vertex position/UV and normal/tangent direction, and record actual differences.
- [x] Publish the WPF release, check package artifacts and create a local Git commit.

## Verification

Tests must verify position/UV/color preservation and triangle order after any split, rather than assuming vertex count stays fixed. UV directions must be known analytically. Include degenerate UVs and negative handedness. Inspect the generated sample YDDs by loading them back with CodeWalker; no UI automation.

## Execution results

- Chosen dependency: MikkTSpaceSharp 0.5.3, a managed port of the reference algorithm, with no Blender/native process dependency. Source: https://github.com/rds1983/MikkTSpaceSharp .
- Sollumz input convention confirmed in https://github.com/Sollumz/Sollumz/blob/main/ydr/vertex_buffer_builder.py ; it calls Blender `mesh.calc_tangents()` before GTA V UV flipping. No Sollumz source is copied into the application.
- Regression red: old converter ignored rotated UVs, failed to split mirrored corners and emitted nonzero tangents without UVs. All three failed by assertion before the implementation.
- Fresh-context review identified validation of unused vertices as too strict. Added an unused-zero-normal regression, observed it fail, and limited attribute validation to referenced vertices.
- Full suite: 272 passed, zero failures/skips.
- Both sample glasses retain 3,980 vertices and 14,760 triangle corners; positions and stored UVs are unchanged at every corner. Handedness matches gen8 at every corner.
- gen8 comparison: 14,675/14,760 (`000`) and 14,674/14,760 (`001`) tangent directions within vector distance 0.0001. Maximum vector distance 0.006442331, average 0.00001950/0.00001968. Previous maximum was 1.9999963. Exact agreement is not claimed; Blender's imported normals and rounding differ.
- Nine tangent tests cover UV directions/signs, mirrored seam splitting, missing/degenerate UVs, invalid indices, serialization, unused vertices and oversized input.
- Existing native materials are not automatically recalculated on every Build. Run Prop Converter again to update an older converted prop. Hair-to-eye shader repairs during Build calculate MikkTSpace as part of rewriting the geometry.
- No new OpenIV or in-game verification was performed; the user requested no UI control.
