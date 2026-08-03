# DRX Packer UI Style Reference

## Minecraft Action Buttons

This is the approved Minecraft-inspired action-button direction tested for the
Status screen. Preserve this reference if the live UI moves to another style.

### Shape and sizing

- Height: `38`
- Font: `Mojangles, Minecraft, Consolas`
- Font size: `14`, semi-bold
- Horizontal content padding: `13`
- Square corners with a `2px` near-black outer frame
- Pixel-aligned rendering with `UseLayoutRounding` and
  `SnapsToDevicePixels`

The three Status actions used column widths of `132`, `146`, and `138`, with a
`6px` gap between buttons. Their icons used size `17` and a `7px` right margin.

### Default appearance

- Standard face: `#5E5E5E`
- Standard light bevel: `#B5B5B5`
- Primary/update face: `#65A94D`
- Primary/update light bevel: `#A5E38B`
- Outer frame: `#090909`
- Bottom/right dark bevel: `#242424`
- Text: white

The bevel is built from two overlaid borders:

- Light border: `BorderThickness="2,2,0,0"`
- Dark border: `BorderThickness="0,0,2,2"`

Use solid fills. Do not use gradients, blur, glow, rounded corners, or
`DropShadowEffect`; these weaken the crisp Minecraft presentation and can make
WPF text look soft at scaled display settings.

### Interaction states

- Hover face: `#6E78A8`
- Hover light bevel: `#AAB6F0`
- Hover text: `#FFFFA0`
- Pressed face: `#3D4260`
- Pressed top/left bevel: `#25283A`
- Pressed bottom/right bevel: `#858FC2`
- Disabled opacity: `0.48`
- Disabled text: `#B0B0B0`

The pressed state reverses the visual weight of the bevel, making the face
appear physically pushed inward.

