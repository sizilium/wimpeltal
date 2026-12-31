# Webgrafiken

Die Bildbögen in `Wimpeltal.Web/wwwroot` stammen aus ImageGen und wurden mit FFmpeg in WebP umgewandelt. `prepare-crops.mjs` berechnet beim Release die Ausschnitte für beide Auflösungen. `WebAssets.*.cs` setzt die Schichten zusammen.

Der Warenbogen schrumpft beim Packen von 5×5 auf 4×4 Porträts. Die Werkzeuge (IDs 15–23) bleiben als Handgrafiken mit je 48×40 Pixeln erhalten. Das Schwert behält ID 24 und nutzt im Paket die letzte Zelle. Waren-IDs für alte Spielstände stabil halten.

## Verwendete Prompts

### bow-galleries.webp

Eingebautes ImageGen mit den Vorlagen `watch-hut.webp`, `buildings-civic.webp` und `main-castle.webp` in dieser Reihenfolge. Der transparente Bogen wird mit FFmpeg auf 480 × 320 Pixel verkleinert (Lanczos, WebP 94). In `archery.js` beziehen sich die Öffnungen auf die ursprünglichen 768 × 512 Pixel je Feld. Bei einer neuen Zeichnung die Lage der Schützen, Geländer und Fahnen auf den vier Gebäuden prüfen.

```text
Create ONE production-ready transparent sprite atlas for a painted medieval village builder. Exactly four separate low, wide architectural add-on pieces, in a precise 2 columns x 2 rows grid with transparent gutters, one centred in each quadrant. Landscape 3:2 sheet. No ground, text, lines around cells, flags or people. Each piece is only the removable top floor of a watch post, cut off flush just below its balcony railing. NO tower shaft, no door, no base, no stilts. Use the three supplied game art sheets as exact painting references. Keep the same warm daylight from upper left, soft hand-painted transitions, fine warm brown contour, grouped chunky highlights, matte material texture, aged oak and uneven terracotta roof tiles. No neon, vector lines, gloss, hard black outlines or excessive small detail. Look from directly in front and slightly above like references. On EACH railing put one small dark shield with a fine brass border and a gold bow and arrow motif just under the central firing position.
TOP LEFT: copy JUST the top lookout storey and shallow hipped red tile roof of reference 1 watch hut, as a low, broad rectangular cap. Same honey orange hand-hewn oak pillars and broad plank railing, same perspective with 72% front, 28% right wall, front eave and sill nearly horizontal and strictly parallel. No flag, no lower floor. Make the central window wide (one third of total width), empty and dark deep brown inside so we can place an archer later.
TOP RIGHT: JUST the octagonal top lookout storey from the slender stone watch tower in the top right of reference 2. A squat wide conical dull red tile roof with a tiny bronze finial above sturdy weathered dark oak beams and plank parapet, with a thin ashlar stone ledge directly below. Symmetric, rounded octagonal front, wide open shadowed brown central bay, NO post across the centre. Very low and broad.
BOTTOM LEFT: ONLY the circular crenellated parapet of a round bastion as on the fortress in top middle of reference 2, open dark recessed interior and a central gap between two chunky stone merlons, muted beige grey stone blocks, small stone corbels underneath. No roof or tower below.
BOTTOM RIGHT: ONLY a small projecting rounded stone oriel balcony with crenellated railing for a royal tower of reference 3. Honey limestone, carved arcade trim and three short tapering stone brackets underneath. Low open front centre between merlons. No roof, no wall behind or below. Each piece cleanly isolated with a transparent background.
```

### buildings-trades.webp

```text
Create an original square high-resolution transparent PNG sprite atlas for a medieval village builder. STRICT exactly three columns by three rows equally sized square cells, NO lines. Nine entirely separate centered illustrations, generous transparent gutters, each building completely inside its own ninth of the canvas. Elevated 3/4 orthographic view from above showing front and right side, same angle for all, warm sun from top left, richly detailed hand-painted storybook comic game artwork with crisp fine dark brown ink edges, saturated earthy colors and chunky grouped highlights, readable small. Radically different architectural silhouettes, show what they do through their shape. NO people, NO animals, NO scenery, no isolated props outside the buildings, no text, no labels, no ground shadows. Fully transparent background. In exact row-major order: Row 1: a broad L-shaped thatched golden hay barn with round silo and hay bales. A piggery with just a small open red tiled lean-to shelter along the far back edge and VERY LARGE EMPTY RECTANGULAR wooden fenced paddock facing viewer occupying entire foreground 65 percent with bare earth, no pigs. A round domed brick bread oven bakery with arched hearth, loaf display and yellow awning. Row 2: An open blacksmith forge under a single sloping charcoal roof, tall black chimney with anvil. A VERY LONG LOW log sawmill with open sided narrow plank canopy, a large circular toothed saw in middle and a single very long log on trestles running left to right across the entire sprite. A massive iron blast furnace with two dark brick chimneys, iron bands and a glowing red crucible. Row 3: a six-sided timber toolmakers workshop with a workbench and hanging tools under a green awning. A tiny open-front butcher shop with a red and cream striped awning and hanging sausages on wooden rail. A very distinct gold smelter with a rounded white stone kiln, copper dome, single copper flue, exposed golden ingots on counter.
```

### buildings-frontier.webp

```text
Create an original square high-resolution transparent PNG sprite atlas for a medieval village builder. STRICT exactly three columns by three rows equally sized square cells, NO lines. Nine entirely separate centered illustrations, generous transparent gutters, each building completely inside its own ninth of the canvas. Elevated 3/4 orthographic view from above showing front and right side, same angle for all, warm sun from top left, richly detailed hand-painted storybook comic game artwork with crisp fine dark brown ink edges, saturated earthy colors and chunky grouped highlights, readable small. Radically different architectural silhouettes, show what they do through their shape. NO people, NO animals, NO scenery, no isolated props outside the buildings, no text, no labels, no ground shadows. Fully transparent background. In exact row-major order: Row 1: a long thin fisher's stilt hut on wooden pier with draped fishing nets and hanging silver fish, blue shingle roof. A tiny low A-frame logging shelter constructed from dark logs, mossy roof to the ground, chopping block and stacked logs under one edge. A shipwright's boatyard with exposed curved ship ribs under high timber gantry on slipway, orange cloth canopy over just one side. Row 2: open-air stonecutter workshop with flat blue slate awning on one side, hoist with pulley and squared cut blocks. Dark coal mine entrance topped by black crags, red timber tipped headframe, coal cart. Golden ore mine deep shaft with tall ochre timber winding tower and yellow-veined crags, gold cart. Row 3: iron mine under rusty red rocks with a diagonal elevated tramway, iron reinforced gate. A pale granite quarry with stepped white rock faces surrounding low timbered tunnel, hand winch and blocks. A living forester's cabin shaped like a steep pine tree with layered deep green wooden shingles and a little nursery of seedlings attached.
```

### buildings-civic.webp

```text
Create an original square high-resolution transparent PNG sprite atlas for a medieval village builder. STRICT exactly three columns by three rows equally sized square cells, NO lines. Nine entirely separate centered illustrations, generous transparent gutters, each building completely inside its own ninth of the canvas. Elevated 3/4 orthographic view from above showing front and right side, same angle for all, warm sun from top left, richly detailed hand-painted storybook comic game artwork with crisp fine dark brown ink edges, saturated earthy colors and chunky grouped highlights, readable small. Radically different architectural silhouettes, show what they do through their shape. NO people, NO animals, NO scenery, no isolated props outside the buildings, no text, no labels, no ground shadows. Fully transparent background. In exact row-major order: Row 1: A compact grand royal headquarters keep with large angled orange spire, a steep blue side dormer, two asymmetrical cream stone gate towers, red heraldic banners and a wide arched door. A squat military fortress with four round crenellated grey stone bastions around central red roof and lowered drawbridge, gold-edged dark blue shield. A single very tall thin octagonal grey stone watchtower with open wooden sentry gallery, red tiled pointed roof and blue shield. Row 2: An open circular training arena with a completely empty pale sand fighting ring in the center, low curved arena walls, timber benches, red pennants on far edge. Same oval arena as just incomplete timber frame, sand floor. A wide warehouses complex with two attached staggered slate blue gables, two large open double doors, bales crates barrels. Row 3: an asymmetrical tall narrow three-storey ochre half-timbered townhouse with projecting bay, steep roof of red tile, ivy, shutters and external stairs. A squat single-storey defensive octagonal timber guardhouse, with red pyramidal roof, low stone base, palisade and gold-rimmed blue shield. A slender tapering windmill tower of lime plaster, conical red shingled cap, central exposed horizontal rotor axle peg but absolutely NO BLADES, no sails, we animate them separately.
```

### professions-alternate.webp

```text
A square game sprite atlas, EXACTLY FIVE columns x FIVE rows of 25 individual beautiful original medieval profession portrait illustrations, regular equal cells, invisible grid, transparent background with clear gaps between portraits. Each individual portrait must sit within its own cell. Shoulder busts in rich saturated hand-painted European storybook comic art with crisp warm ink contours, warm light from upper left, lively proud expressions and varied hair colors. One oversized unique tool or product at the shoulder per adult character, faces looking up toward the right. No text, no frames, no badges, no backgrounds. Strict order LEFT to RIGHT in each row.
Row 1: red hood bearded man porter with crate, navy sailor woman striped shirt with oar, brown cap woman labourer with shovel, yellow leather cap woman builder with wooden mallet, red-haired female lumberjack with axe.
Row 2: brunette sawyer man with hand saw, grey-haired female mason with chisel and stone block, green hood bearded male forester with sapling, soot-stained female miner in candle helmet with pickaxe, smelter woman tinted goggles orange molten ladle.
Row 3: blue sunhat fisherman with beard and fish, blond adult swineherd woman holding pink pig, sturdy female red headband butcher in white apron with cleaver, straw hat male farmer holding wheat, floury white cloth cap woman miller with flour sack.
Row 4: baker man tall white chef hat holding baguette, female shipwright with miniature wooden boat, grey male toolmaker with pliers, muscular female blacksmith with steel anvil and hammer, red scarf male geologist holding large turquoise crystal.
Row 5: five FEMALE medieval knights, women with visible faces and long braided hair in progression of rank: plain brown padded coif recruit woman, steel kettle helmet and green tunic woman, silver chainmail female guard with blue crest, golden open visor woman knight with red feather, ornate golden winged helm woman captain with purple plume. Keep all 25 silhouettes separate, fully inside respective cells.
```

### professions.webp

```text
A square game sprite atlas, EXACTLY 5 columns x 5 rows of 25 individual beautiful original medieval job portrait icons, regular equal cells, invisible grid, pure transparent background with clear gaps. Each cell is the same size. Tiny readable shoulder busts in rich saturated hand-painted European storybook comic art with crisp warm ink edges, soft warm light from upper left, lively expressions, varied genders faces hair colors, isolated. One oversized unique tool or product at the shoulder and one signature head covering per character. No text, no frames, no badges, no backgrounds. Follow this precise sequence LEFT to RIGHT in every row.
Row 1: red hood woman carrier with crate, navy sailor man striped shirt with oar, brown cap labourer with shovel, yellow leather cap builder with wooden mallet, red beard lumberjack with axe.
Row 2: brunette sawyer woman with hand saw, grey moustached mason with chisel and stone block, green hood woman forester with sapling, soot-black miner in candle helmet with pickaxe, smelter man tinted goggles orange molten ladle.
Row 3: blue sunhat fisherwoman with fish, blond swineherd boy holding pink pig, stout red headband butcher in white apron with cleaver, straw hat woman farmer holding wheat, floury white cloth cap miller with flour sack.
Row 4: baker woman tall white chef hat holding baguette, shipwright with miniature wooden boat, grey toolmaker with pliers, muscular blacksmith with steel anvil and hammer, red scarf geologist holding large turquoise crystal.
Row 5: five strikingly different medieval guards in clear progression of rank: plain brown padded coif recruit, steel kettle helmet footman and green tunic, silver chainmail guard with blue crest, golden visor knight with red feather, ornate golden winged helm captain with purple plume. Keep all 25 silhouettes separate, fully inside respective cells.
```

### forest-stone.webp

```text
Game art asset sheet. Square, exactly 3 by 3 aligned grid of NINE different isolated full single objects on transparent background; each in its own equally sized square cell, perfectly centered with generous transparent gutter, no dividers, text, ground, shadows or bases. For an original lush medieval village strategy game, slightly elevated 3/4 view. Premium vibrant hand-painted storybook comic look designed for small readable silhouettes, big soft sculpted leaf clusters, thick tiered boughs with rich mid-tone greens, soft blue-green shaded lower planes, warm yellow-green upper left light, subtle ink edges. Keep detail grouped, no sparse noisy individual leaves, no black outlines. Trees about 1.3 times as tall as wide, visibly grounded short warm chestnut brown trunk centered. Row 1: a full round bright grass-green European oak, a deep emerald stout tiered spruce with dense boughs, a single arching palm. Row 2: a mangrove with visible branching roots, a tiny young fir sapling, a tiny young oak sapling. Row 3: a low cluster of three angular blue-grey slate boulders, a cluster of two warm sandstone boulders, a small single blue-grey rock. All objects fully inside their cells, no overlap. No highlights of pure white.
```

### watch-hut.webp

```text
An isolated sprite for our original medieval village strategy game. A single tiny fortified timber watch hut, short one-storey square defensive blockhouse with a raised covered sentry gallery, one warm vermilion red pyramidal tiled roof, small pointed wooden palisade flanking the entrance, stone footings, an unmistakable deep blue heater shield with golden rim on front and one little triangular red pennant. Elevated 3/4 orthographic view looking down at the front and right side. Rich detailed warm hand-painted storybook comic illustration, chunky grouping, readable at tiny size, subtle brown ink edges, warm sunlight from upper left. Squat silhouette wider than tall aspect 1.25:1 overall, fill image, centered, entirety visible on transparent background. No lawn, ground, shadow, person or text.
```

### Wahrzeichen und Bogenmacherei in 2.3.184

ImageGen mit transparentem Hintergrund und dem Gebäudebogen des Spiels als Stilvorlage. Die drei Bögen verwenden folgende gemeinsame Vorgabe und jeweils die darunterstehenden neun Motive. Für `monuments.webp` die 26 Fassaden einzeln freistellen und ausrichten. Die Gerüste bleiben separat. Die Flügel der Mühlen, bewegliche Details und Arbeiter ergänzt das Spiel.

```text
Create a SQUARE transparent 3 by 3 SPRITE SHEET of nine distinct NEW, crisp, very finely hand-painted medieval strategy buildings for my game. First image is style, lighting, paint texture, size, view and EXACT layout reference. The second image is for thematic motif only (ignore its viewpoint and old scaffolding). Repaint using the FIRST image style. Camera slightly above, parallel projection, from front RIGHT, as in the stone castle in first reference. EVERY building must clearly show a sunlit front facade on LEFT 70% and darker receding RIGHT SIDE WALL on RIGHT 30%, with parallel edges going UP-RIGHT, visible tiled roof planes, vertical verticals. NEITHER flat frontal NOR rotated diamond. Warm top-left light. Chunky fieldstone blocks, dark timber, very clear fine dark ink edges, vermilion and blue glazed roof tiles, clean round shapes. Exactly ONE VERY LARGE ARCHED dark wooden door per building, height one QUARTER of building, flush at the very bottom of front face, at 42 percent of width from left. Buildings designed around the door, only 2 to 3 floors. Fill each equal square cell at 88 percent height or width. Even invisible grid, three rows, three columns, physically separate silhouettes centered at (1/6, 3/6, 5/6) in both axes. Preserve a clear transparent margin around every building. NO scenery, floor, ground, people, words, numbers, lines between cells, cast shadows, glow outside silhouettes or props outside. Crisp original game art, NOT blurry. In exact row-major order, one per cell:
```

#### Bogen 1

```text
Row 1, position 1: Empire granary warehouse with ochre steps, slate teal stepped gable roof, wheat sheaves and gold eagle crest, loading crane on right
Row 1, position 2: Crowned windmill tower red tile cap, creamy plaster, round iron hub on upper facade (NO BLADES, game adds animated sails later), grain sacks
Row 1, position 3: Guild inn red gable roof flower boxes, dark wood beams, golden lute sign
Row 2, position 1: Royal iron furnace workshop with two tall brick chimneys, golden crown relief, glowing hot forge on right annex
Row 2, position 2: Slender stone beacon watchtower, star on front, raised square battlement brazier on top with a bright orange fire
Row 2, position 3: Fortified blue heron castle, round corner towers, slate blue pointed spires, heron banners and tall central portcullis
Row 3, position 1: Guild sawmill with a large metal saw, stacks of logs, blue slate peaked roof
Row 3, position 2: Red shingle twin-towered gatehouse with conch and stone statues either side of single arched door
Row 3, position 3: Ivory stone brewhouse cloister, barley crest, a bell turret, copper vats and casks on right
```

#### Bogen 2

```text
Row 1, position 1: Round sandstone jousting arena with open interior sand floor red tiled covered stands, banners and large main gate facing front
Row 1, position 2: Purple roof weaponsmith with big silver anvil sign, hot forge inside side bay and chimney
Row 1, position 3: Teal fish market storehouse with gold stepped gable, big silver fish sign, hoist on right
Row 2, position 1: Royal walled rose garden with glass domed orangery in gold ribs and teal glass, climbing pink roses on gate, wheat sheaves
Row 2, position 2: Astronomer's windmill with mint copper dome and large brass telescope, star and moon ornaments, attached smaller round windmill with bare circular axle without sails to right
Row 2, position 3: Sword guild red roof with crossed swords blazon, twin chimneys and glowing forge to right
Row 3, position 1: Tall beacon tower with conical red tiled roof, green dragon vane, big open lookout with lit brazier, red pennant emblem
Row 3, position 2: Harvest farm manor, timber and plaster with red tiles, bell gable with patinated green cupola and checkered blue diamonds shield
Row 3, position 3: Royal library storehouse with blue slate spires, open book of gold and crown over a grand doorway
```

#### Bogen 3

```text
Row 1, position 1: Royal gold foundry, crowned with a golden swan, red tile roof, black chimney, gold ingots and bright crucible to one side
Row 1, position 2: Monastic brewery with red tiled roofs, hops climbing, a small low round fountain at the side, wooden barrels
Row 1, position 3: Round tournament arena of heavy timber with an open central sand pit, recessed bleachers inside the ring, peaked teal roofs maroon and cream pennants, crossed swords shield above gate
Row 2, position 1: White sandstone caravanserai with an ornate Moorish arch faced with turquoise enamel, cobalt crescent dome, red awnings
Row 2, position 2: Massive grey stone stronghold with high battlements and twin pointed slate towers, red striped banners, one deep portcullis entry
Row 2, position 3: Cathedral bell foundry with a huge brass bell hanging in an open belfry ABOVE the large entrance, teal tile roof, chimney, visible forge fires, side wheel on right
Row 3, position 1: Gold mint, teal stepped gables flanked by small corner turrets, large gold sundial over entrance, gold ingots
Row 3, position 2: Peace palace, cream stone, tall red roof corner towers with conical tiled roofs, blue central pediment with one large white dove in blue medallion and golden laurel, extra large single wooden gate at GROUND level, two steps only, trailing ivy
Row 3, position 3: Compact alternative Peace palace with blue conical towers, red roofs and dove shield above a huge arched double door, visible right wing
```

### bowyer.webp

```text
Create one single premium hand painted game asset with real transparent background. Redraw the small green roof bowyer's workshop from the second reference (just the workshop, no scene, no characters) in exactly the professionally painted style of the buildings in the FIRST reference, especially the blue roofed warehouse and red tiled residence. One crisp, inviting, charming medieval craftsman's house, warm chunky chestnut beams, plaster and short fieldstone footings, mossy olive-green handmade overlapping shingle roof. Rich painted texture, tiny edge wear and wood grain, sunlit upper left, warm dark thin ink contour like the first reference, correct depth, visible narrow right wall receding upward and right, parallel lines. Square composition. Match precise layout of reference 2 as game animations depend on it. Complete silhouette cropped close with 4% clear margin. Width to height ratio of house 1.10. Front wall 80% of width. OPEN shadowed timber work bay in LEFT FRONT from x=9% to x=40% of building width with a low wooden workbench projecting towards us across that opening at 81% height. Leave the dark alcove completely EMPTY behind the workbench for an animated worker to be added later. On right half of front wall a single full-size closed arched wooden door with iron hinges and light stone arch, CENTRE X=54% of building width, door height 37% of building, flush to ground. Just above the doorway a small gable with an unmistakable golden curved bow crossed with an arrow on a deep green circular wood plaque. Along the narrow RIGHT side a wood rack with long curved bows and a quiver of red-fletched arrows. Avoid extraneous decoration or clutter. No chimney, no people, no flags, no lettering or other signage, no floor, no exterior shadow, no grass, no background.
```
