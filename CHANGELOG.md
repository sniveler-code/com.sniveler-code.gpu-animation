# Changelog

All notable changes to this package are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/2.0.0.html).

## [1.4.0] - 2026-12-10

### Changed
- **Faster runtime animation processing:** moved index allocation to Burst-compiled jobs and optimized animation playback, transition evaluation, and LOD synchronization for higher frame rates with large crowds.
- **Zero-allocation GPU uploads:** baked animation matrices are uploaded directly to the GPU without temporary copies, and internal buffers reuse staging memory to eliminate per-call GC allocations.
- **Improved memory layout:** compacted runtime animation components and reduced per-entity buffer overhead for higher ECS chunk density and better cache performance.
- **Faster GPU skinning shaders:** optimized bone index handling, skipped redundant frame sampling when interpolation is not needed, and streamlined normal/tangent skinning.
- **More reliable baking & samples:** added avatar fallback extraction for imported rigs and refreshed LOD generation, inspector UI, and the `DemoZone1` crowd sample.
- **Cleaner editor & shader internals:** resolved an `AnimatorUtils` editor/runtime naming conflict, centralized shader property IDs, and standardized editor icon asset names.

### Added
- **Clip FPS clamping:** animation clip FPS is now safely clamped to `1–255` with a warning when out of range.
- **Live WebGPU Demo & package docs:** added interactive WebGPU demo links in `README.md`, `CHANGELOG.md`, and `LICENSE.md` (MIT).

### Fixed
- **Fast Enter Play Mode (Domain Reload disabled):** resets Prefab Mode preview state and restores the fallback GPU buffer when entering Play Mode.
- **Editor GPU memory leaks:** ensures Prefab Mode preview buffers are released on assembly reload and editor shutdown.

### Removed
- Unused PRO placeholder classes and obsolete internal editor APIs.

## [1.3.2] - 2026-07-07

### Changed
- Updated package compatibility for Unity 6000.5+.
- Simplified SubScene discovery in `GenerateProcessor` by removing redundant Unity 6000 preprocessor directives.
- Refined Shader Graph creation logic in `ShaderTemplateCreator` for Unity 6000.5+.

## [1.3.1] - 2026-07-06

### Added
- Animation preview in Prefab Mode with playback controls in the `AnimatorAuthoring` inspector.
- Scene View wireframe visualization for animated models to aid debugging.

### Changed
- Refactored `AnimatorAuthoringEditor` to upload preview frame state via `GraphicsBuffer` and improved editor `GraphicsBuffer` resource management.
- Centralized the `_SnivelerInstanceAnimState` shader property ID across editor and runtime.

### Fixed
- Scene View now repaints reliably when changing the preview animation frame from the inspector.

## [1.3.0] - 2026-07-06

### Changed
- Overhauled `AnimatorProcessSystem` with a double-buffered, Burst-compiled branchless pipeline to substantially reduce CPU overhead at high entity counts.
- Optimized animation systems and renderer logic and removed unnecessary dependencies.

## [1.1.0] - 2026-06-28

### Added
- Code generator now emits a typed `Enum` for animator parameters in addition to `byte` constants.
- Internal `AnimatorLogger` diagnostics utility.

### Changed
- Animation playback speed is now read directly from the Animator State's `speed` (`float` instead of `byte`).
- Linked SubScenes are automatically unloaded/closed during baking to prevent state conflicts when saving prefabs.
- Removed unused transition `Duration` data to reduce `BlobAsset` size.

### Fixed
- Fixed transition exit-time frame calculation to prevent artifacts on looping animations.
- Bound a dummy global `GraphicsBuffer` on initialization and before baking to eliminate unset-buffer warnings.

## [1.0.0] - 2026-06-07

### Added
- Initial release of GPU Animation Entities (Lite) for Unity DOTS (ECS, Jobs, Burst) and URP.
- One-click Editor baking window converting rigged `SkinnedMeshRenderer` + `Animator` prefabs into `BlobAsset`-backed DOTS prefabs with automatic LOD generation.
- GPU Linear Blend Skinning (LBS) vertex shader and URP Shader Graph custom animation node templates.
- `DemoZone1` massive crowd stress-test sample.
