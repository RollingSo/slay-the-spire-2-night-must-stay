# Duchess effects

The game loads `duchess_assets/regalia.png` and `duchess_assets/duchess_transition.png`. Arachne is only used during authoring. The two editable archives are the base motifs and the final Reverse Time and Midnight Waltz overlays.

To rebuild, copy both Python scripts into an empty working directory. Use Python with NumPy and Pillow, and the Arachne 0.2.0 CLI. The scripts recreate their respective archives and overwrite any existing archive edits in that directory.

1. Run `python bake.py <path-to-arachne>`.
2. Rename the generated `regalia.png` to `before.png`.
3. Run `python duet.py <path-to-arachne>`. It verifies that only cells 11 and 12 changed.
4. Compare the final `regalia.png` and `transition.png` against the runtime atlas and transition texture before replacing either.

Build `tools/duchess_vfx_preview` and launch Godot Mono with `--path tools/duchess_vfx_preview --rendering-method mobile --disable-vsync -- --regalia`. The same-frame check swaps viewport order and reports mean draw callback and viewport GPU time in microseconds. Cases 0–14 follow the attack enum. Cases 15–21 cover slash, echo, rewind, waltz prelude, waltz impact, empty viewport and five simultaneous impacts. The check also verifies natural cleanup. The older equivalence modes exercise the procedural fallback.
