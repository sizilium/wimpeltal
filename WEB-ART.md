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

## Hafen, Werft und Schiffsleiste

`art/sea-works.webp` (immer geladen, sobald ein Hafen oder eine Werft im Bild ist), `art/sea-stages.webp` (Baustellen, Schäden, Trümmer, erst bei Bedarf) und `art/ship-ui.webp` (Zeichen der Schiffsleiste) sind mit dem Bildgenerator von Codex gemalt. Lagerhaus und Werkstatt der Werft beruhen auf den früheren Bildern des Spiels. Für Steg und Helling diente eine Ansicht des bisherigen Modells als Vorlage, damit Pfähle, Kanten und Winkel stimmen; danach wurde jedes Bild über seinen Umriss auf diese Vorlage ausgerichtet, im Farbton angeglichen (Holz graubraun, Kran dunkler, Häuser etwas blasser) und gepackt. Die Lagen stehen in der erzeugten Datei `sea-art.js`.

`art/sea-houses.webp` (Hafen, Werft und Schiff im Baumenü und auf den Hausseiten) ist kein eigenes Gemälde: Die drei Felder zu 336 Punkten zeigen die Zeichnung des Spiels ohne Boden, gross aufgenommen und verkleinert. Nach Änderungen an diesen Bildern neu aufnehmen.

### sea-works.webp: Steg (Lage 1, Vorlage aus dem Spiel als Bild 1; 2 und 5 gleich)

```text
Image 1 is an exact GEOMETRY template of a wooden harbour jetty for a strategy game, seen in the game's fixed elevated orthographic 3/4 view. Repaint this object as a finished game sprite. KEEP the geometry of image 1 precisely: same position and size in the frame, same outline of the deck, same angles of all edges, same direction of the planks, same number and places of the piles below. It is NOT to be rotated, tilted or given perspective.
Replace its flat computer look by a lovingly painted jetty: broad weathered hand-hewn oak planks of slightly different width and tone with worn edges, nail heads, a few gaps and a little moss; heavy squared edge beams around the deck joined with iron straps; stout round piles below with rope lashings and iron bands, darker, damp and a little green towards their lower ends, the piles end in a straight cut. The deck is completely EMPTY: no bollards, no barrels, no ropes, no railings, no lanterns on it.
Image 2 is the STYLE reference from the same game (a finished harbour building): match its hand-painted storybook comic rendering exactly, warm honey-brown oak with visible grain and chunky grouped highlights, crisp fine dark brown ink contours, warm sunlight from the top left, rich saturated colours, same level of detail. Fully transparent background, no ground, no water, no shadow on the ground, no people, no flags, no text, nothing else.
```

### sea-works.webp: Steg Lage 0 (3 gleich)

```text
Image 1 is an exact GEOMETRY template of a wooden harbour jetty for a strategy game, seen in the game's fixed elevated orthographic 3/4 view: the camera looks DOWN on it. Repaint this object as a finished game sprite. KEEP the outline of image 1: same position and size in the frame, same rectangle, same number and places of the piles below.
VERY IMPORTANT: the big rectangle is the flat TOP SURFACE of a low walkway lying horizontally above the water, NOT a fence and NOT a wall. To make that obvious change the direction of the planks: about seven long broad planks run HORIZONTALLY from the left end to the right end, parallel to the long side, with staggered butt joints, a few nail heads, worn lighter in the middle where people walk. Along the lower edge of the rectangle the FRONT SIDE of the jetty is visible as one clearly darker horizontal beam in shadow, about one ninth of the height of the rectangle, and below it the stout round piles with rope lashings and iron bands stand free, darker, damp and slightly green at their lower ends, straight cut. Along the upper edge runs a low squared curb beam. No diagonal braces. The deck is completely EMPTY.
Wood colour: weathered GREY-BROWN oak, sun-bleached and salty, low saturation, NOT orange, NOT honey; the piles darker. Only few dark inner lines: the planks are separated by soft thin brown joints, the strong dark ink contour is kept for the outline of the whole object.
Image 2 is the STYLE reference from the same game (a finished harbour building): match its hand-painted storybook comic rendering exactly, oak with visible grain and chunky grouped highlights, crisp fine dark brown ink contours, warm sunlight from the top left, calm natural colours, same level of detail. Fully transparent background, no ground, no water, no shadow on the ground, no people, no flags, no text, nothing else.
```

### sea-works.webp: Helling (Lage 1, 0 bis 5 gleich)

```text
Image 1 is an exact GEOMETRY template of the slipway of a medieval shipyard (an inclined timber track on which a ship is built and launched), seen in the game's fixed elevated orthographic 3/4 view. Repaint this object as a finished game sprite. KEEP the geometry of image 1 precisely: same position and size in the frame, same angles, same two long parallel rails at the same places, same cross sleepers below them, same supporting posts. It is NOT to be rotated, tilted or given perspective. Between the sleepers one looks through: transparent there.
Replace its flat computer look by a lovingly painted one: two heavy squared oak rails, worn smooth and shiny with tallow, joined with iron straps; thick rough-hewn dark sleepers of slightly different shape with iron dogs and bark remains; stout posts with wedges and rope lashings, a little moss at the low ends. Nothing lies on it.
Image 2 is the STYLE reference from the same game (a finished harbour building): match its hand-painted storybook comic rendering exactly, warm honey-brown oak with visible grain and chunky grouped highlights, crisp fine dark brown ink contours, warm sunlight from the top left, rich saturated colours, same level of detail. Fully transparent background, no ground, no water, no shadow on the ground, no people, no flags, no text, nothing else.
```

### sea-works.webp: Balken, Teile von Hafen und Werft, Waren

```text
A sprite sheet of SEVEN separate long construction parts for a harbour and a shipyard, each lying exactly HORIZONTALLY, one below the other in seven rows, each spanning about 88 percent of the sheet width, perfectly straight and level, flat view without any perspective. Landscape format 3:2. From top to bottom:
1. A strong squared oak beam seen from the side, thickness about 1/22 of its length, axe marks, a few iron nails, plain sawn ends.
2. A round wooden scaffold pole, thickness about 1/26 of its length, bark remains, rope lashings near both ends and in the middle.
3. A footbridge seen STRAIGHT FROM ABOVE: about 22 short planks laid side by side across the walking direction, each slightly different in width and tone, two thin edge beams along the long sides, nail heads; width of the bridge about 1/6 of its length. Evenly lit from end to end.
4. A scaffold walkway seen STRAIGHT FROM ABOVE: three long boards side by side running lengthwise, tied with rope in three places; total width about 1/12 of its length.
5. A wooden ladder lying on its side, two rails and about 14 rungs, height about 1/9 of its length, see-through between the rungs.
6. A crane jib: a strong tapering squared oak beam, thick at the left end with a wrapped rope and an iron collar, thinner at the right end with an iron fitting holding a big round wooden pulley wheel, iron straps in between; thickness about 1/12 of its length.
7. A thick hemp rope, straight, twisted strands, thickness about 1/40 of its length.
The attached images are STYLE references from the same game: match their hand-painted storybook comic rendering exactly: warm honey-brown oak with visible grain and chunky grouped highlights, crisp fine dark brown ink contours, warm sunlight from the top left, rich saturated colours. Fully transparent background, generous empty space between the objects, no ground, no shadows on the ground, no people, no text, no labels, no grid lines.
```

```text
A square sprite sheet with EXACTLY 3 columns x 3 rows of nine separate harbour objects, each centred in its own equal cell with wide transparent gutters, nothing touching. Elevated orthographic 3/4 view as in the references (except where stated). Row by row:
Row 1: (1) a short stout mooring bollard of dark oak with an iron cap and two turns of thick rope around it; (2) a neat coil of thick hemp rope lying flat, seen from above at the same angle; (3) a tall slender wooden lantern post, curved iron arm, warm glowing lantern hanging from it, very tall and narrow.
Row 2: (4) the MAST of a harbour crane without its arm: a very stout upright oak post about five times as high as wide, iron bands, standing in a cross-shaped timber foot with four short diagonal braces, an iron swivel socket on top, upright, symmetrical; (5) a big wooden TREADWHEEL seen EXACTLY FROM THE SIDE as a perfect circle: outer rim, eight spokes, round hub with iron, transparent between the spokes; (6) a drying rack for fishing nets seen EXACTLY FROM THE FRONT: two upright posts with a cross pole, a draped net with red and cream floats, a few small silver fish hanging.
Row 3: (7) a heavy forged iron crane hook with a round iron block above it, upright; (8) a small square wooden loading pallet with a rope sling whose four ropes meet at a ring above it, empty; (9) a single upright round mooring pile of dark wet oak with iron band and rope lashing at its top, green with algae at its lower end, narrow and tall, cut straight below.
The attached images are STYLE references from the same game: match their hand-painted storybook comic rendering exactly: warm honey-brown oak with visible grain and chunky grouped highlights, crisp fine dark brown ink contours, warm sunlight from the top left, rich saturated colours. Fully transparent background, generous empty space between the objects, no ground, no shadows on the ground, no people, no text, no labels, no grid lines.
```

```text
A square sprite sheet with EXACTLY 3 columns x 3 rows of nine separate shipyard objects, each centred in its own equal cell with wide transparent gutters, nothing touching. Elevated orthographic 3/4 view as in the references. Row by row:
Row 1: (1) a black iron tar cauldron hanging by a chain from a tripod of three poles above a small wood fire with glowing embers, tar dripping over its rim; (2) two sturdy saw horses standing side by side carrying one long thick plank, a few curled wood shavings below, wide object; (3) a pitch barrel with iron hoops, tar stains and a brush leaning on it.
Row 2: (4) ONE single long freshly sawn light plank lying on the ground, direction exactly left to right; (5) ONE single bluish steel bar lying on the ground, direction left to right; (6) a neat thick coil of hemp rope with one loose end.
Row 3: (7) a stout short oak post rammed into the ground with several turns of thick rope around it; (8) a small heap of curled wood shavings and chips, flat and wide; (9) a small festive wooden speaker's platform on four legs with a railing and a few steps on its right side, made of light new wood.
The attached images are STYLE references from the same game: match their hand-painted storybook comic rendering exactly: warm honey-brown oak with visible grain and chunky grouped highlights, crisp fine dark brown ink contours, warm sunlight from the top left, rich saturated colours. Fully transparent background, generous empty space between the objects, no ground, no shadows on the ground, no people, no text, no labels, no grid lines.
```

```text
A landscape sprite sheet with EXACTLY 4 separate objects in ONE row, each centred in its own equal cell with wide empty gutters, nothing touching. Image 1 shows the goods icons of the same game: match their hand-painted rendering, outline weight, warm light from the top left, size impression and 3/4 view exactly.
(1) one small beer barrel of honey-brown oak with iron hoops and a brass tap in front, standing upright; (2) one round wooden shield painted steel blue with a golden boss and iron rim, leaning slightly, seen from the front; (3) one closed wooden crate with dark frame boards; (4) a bundle of three longbows and arrows tied with a cord, lying slanted.
Fully transparent background, no ground, no shadows, no text, no people.
```

### sea-stages.webp: beschädigter Steg und Helling

```text
Image 1 is a finished game sprite. EDIT it: the result must be the SAME picture, same size, same position in the frame, same outline, same angles, same colours, same painting, pixel for pixel wherever nothing is broken. Fully transparent background, no ground, no water, no shadows on the ground, no people, no text, no flames, no smoke, no red marks.
A ship has rammed this wooden harbour jetty twice. Image 2 is the same picture with two red areas: break the deck open exactly in these two places and nowhere else: a big ragged hole from the outer edge into the deck, planks snapped off with long pale fresh splinters, a few planks hanging down, the edge beam snapped through, the pile below it broken off or leaning; through the holes one looks at nothing: fully transparent there. Around the holes a few cracks. Everything farther away stays untouched.
```

```text
Image 1 is a finished game sprite. EDIT it: the result must be the SAME picture, same size, same position in the frame, same outline, same angles, same colours, same painting, pixel for pixel wherever nothing is broken. Fully transparent background, no ground, no water, no shadows on the ground, no people, no text, no flames, no smoke, no red marks.
Two big stones of a trebuchet have hit this timber slipway. Image 2 is the same picture with two red areas: wreck the slipway exactly in these two places and nowhere else: both rails snapped through with long pale splinters and pushed out of line, sleepers broken or missing, one post split, iron straps torn loose, charred black burnt ends with a few dark ash stains. Between the broken parts one looks through: transparent. Everything farther away stays untouched.
```

### sea-stages.webp: getroffene Häuser, leicht und schwer

```text
Image 1 is a finished game sprite. EDIT it: the result must be the SAME picture, same size, same position in the frame, same outline, same angles, same colours, same painting, pixel for pixel wherever nothing is broken. Fully transparent background, no ground, no water, no shadows on the ground, no people, no text, no flames, no smoke, no red marks.
The building, a half-timbered harbour storehouse with a blue slate roof, has been hit by ONE stone of a trebuchet: one ragged hole in the front slope of the roof with a few broken battens and missing tiles, loose tiles around it, one cracked and slightly blackened timber, a crack in the wall. Moderate damage, the building is still in use.
```

```text
Image 1 is a finished game sprite. EDIT it: the result must be the SAME picture, same size, same position in the frame, same outline, same angles, same colours, same painting, pixel for pixel wherever nothing is broken. Fully transparent background, no ground, no water, no shadows on the ground, no people, no text, no flames, no smoke, no red marks.
The building, a half-timbered harbour storehouse with a blue slate roof, has been hit by several stones and has burnt for a while: a big collapsed hole in the roof showing charred black rafters, many tiles missing, the ridge sagging, a second hole in the gable, broken and blackened timbers, soot marks above the openings, cracked stones at the base, rubble only directly at the foot of the walls inside the old outline. It still stands.
```

### sea-stages.webp: Baustelle, früh und spät

```text
Image 1 is a finished game sprite. EDIT it: the result must be the SAME picture, same size, same position in the frame, same outline, same angles, same colours, same painting, pixel for pixel wherever nothing is broken. Fully transparent background, no ground, no water, no shadows on the ground, no people, no text, no flames, no smoke, no red marks.
Show the building, a open shipyard shed with a red tiled roof, while it is being BUILT, early stage: only its stone foundation, the wooden floor and the bare timber skeleton of the walls stand: fresh light oak posts, sills, braces and the top plates, and the first bare gable frame. NO wall filling, NO roof, NO rafters beyond the gable, no doors, no goods, no lantern. One looks through between the posts: transparent. All parts stand exactly where they are in the finished picture.
```

```text
Image 1 is a finished game sprite. EDIT it: the result must be the SAME picture, same size, same position in the frame, same outline, same angles, same colours, same painting, pixel for pixel wherever nothing is broken. Fully transparent background, no ground, no water, no shadows on the ground, no people, no text, no flames, no smoke, no red marks.
Show the building, a open shipyard shed with a red tiled roof, while it is being BUILT, late stage: the walls are finished, the roof is a complete open skeleton of fresh light oak rafters, ridge beam and horizontal battens WITHOUT any tiles, one looks through between them: transparent. No chimney top, no lantern, no shield, no goods in front, doors not yet hung. All parts stand exactly where they are in the finished picture.
```

### sea-stages.webp: Trümmer

```text
A landscape 3:2 sprite sheet with EXACTLY 3 columns x 2 rows of six separate broken harbour parts, each centred in its own equal cell with wide transparent gutters, nothing touching. Elevated orthographic 3/4 view as in the references.
Row 1: (1) the lower half of a harbour crane mast: a very stout dark oak post in a cross-shaped timber foot with four short braces, snapped off at half its height with long pale splinters, the iron band bent, a torn rope hanging; (2) the broken off upper part of the same mast together with the snapped crane arm and its pulley, lying on the ground, rope tangled around it, wide object; (3) a broken wooden treadwheel, a quarter of the rim missing, spokes snapped, leaning, seen nearly from the side.
Row 2: (4) a small heap of broken planks and splinters; (5) three snapped planks floating flat side by side, seen from the same angle, no water painted; (6) a neat stack of six fresh light new boards with a mallet and a box of nails on top.
The attached images are STYLE references from the same game: match their hand-painted storybook comic rendering exactly: dark weathered brown oak with visible grain and chunky grouped highlights, crisp fine dark brown ink contours, warm sunlight from the top left, rich saturated colours. Fully transparent background, generous empty space between the objects, no ground, no shadows on the ground, no people, no text, no labels, no grid lines.
```

### ship-ui.webp: zehn Zeichen der Schiffsleiste

```text
A sprite sheet of TEN toolbar icons for the orders of a ship in a medieval strategy game: EXACTLY 5 columns x 2 rows, landscape 3:2, every icon centred in its own equal cell and filling about 78 percent of it, wide transparent gutters, nothing touching. The icons will be shown only 40 pixels large on a phone: ONE bold simple motif each, big chunky forms, strong silhouette, clear differences between all ten, few small details.
Row 1, left to right:
(1) SAIL: a small medieval cog with one big billowing cream square sail with a red stripe, seen from the side, sailing to the right, a small curl of blue water at the bow.
(2) STEERING WHEEL: a big wooden ship's wheel, exactly from the front, eight handles, iron hub, one brass mark at the top.
(3) LOADING: an iron crane hook on a thick rope holding a big wooden crate.
(4) AUTOMATIC ROUTE: two small wooden jetties with blue-roofed harbour houses left and right, above and below them two big golden curved arrows forming a closed loop between them.
(5) HARBOUR: one blue slate roofed half-timbered harbour house with a short wooden jetty on piles reaching into blue water, the design of image 2, strongly simplified.
Row 2, left to right:
(6) FREE COAST: an empty sandy shore with a grassy hill and blue waves in front, and a tall blue and gold flag planted in the sand, no house.
(7) FOUND A HARBOUR: a wooden signpost board with an iron anchor on it, rammed into a small mound of sand, with a mallet leaning against it.
(8) EQUIP AN EXPEDITION: an open wooden chest packed with boards, a rolled blanket and a coil of rope, a small red and white flag sticking out.
(9) ANCHOR: one big forged iron anchor with a wooden stock and a short piece of thick rope, front view.
(10) LOST SHIP: the stern of a small wooden ship sinking steeply into blue waves, broken mast with a torn sail.
Image 1 is the STYLE reference: existing toolbar icons of the same game. Match it exactly: hand-painted storybook comic rendering, warm oak with chunky grouped highlights, blue-grey iron, crisp dark brown ink contours of the same strong weight, warm light from the top left. Fully transparent background, no frames, no buttons, no circles behind the icons, no text, no labels, no shadows on the ground.
```

### ship-ui.webp: Rundfahrt und Hafen, zweite Fassung

```text
ONE toolbar icon for a medieval strategy game: AUTOMATIC TRADE ROUTE of a ship. Two very thick golden curved arrows chase each other and form one big closed circle; in the middle of the circle, large, a small simple medieval cog with one cream and red sail. Nothing else.\n Image 1 is the STYLE reference: existing toolbar icons of the same game. Match it exactly: hand-painted storybook comic rendering, warm oak with chunky grouped highlights, blue-grey iron, crisp dark brown ink contours of the same strong weight, warm light from the top left. The icon is shown only 40 pixels large on a phone: one bold simple motif, big chunky forms, few details. Square image, the motif centred and filling about 80 percent. Fully transparent background, no frame, no button, no text, no shadow on the ground.
```

```text
ONE toolbar icon for a medieval strategy game: a small HARBOUR. Left and behind: one small half-timbered harbour house with a blue slate roof, taking less than half of the picture. From it a long broad wooden jetty on five thick round piles runs towards the lower right over bright blue water with white wave curls, a big iron and wood mooring bollard with rope at its end. The jetty is the dominant form.\n Image 1 is the STYLE reference: existing toolbar icons of the same game. Match it exactly: hand-painted storybook comic rendering, warm oak with chunky grouped highlights, blue-grey iron, crisp dark brown ink contours of the same strong weight, warm light from the top left. The icon is shown only 40 pixels large on a phone: one bold simple motif, big chunky forms, few details. Square image, the motif centred and filling about 80 percent. Fully transparent background, no frame, no button, no text, no shadow on the ground.
```

### sea-works.webp: Ausguck am Hafen (`tower`, `parapet`)

Gemalt mit Codex Astra, Vorlagen: das Lagerhaus und ein Wachposten des Spiels. `parapet` ist die vordere Brüstung desselben Bildes, sie wird vor den Ritter gezeichnet.

```text
Use your built-in image generation tool (imagegen skill, built-in mode) to make ONE image with a real transparent background, then copy it into the current folder as tower.png. Do nothing else, read no other folders.
Style references, attached: store.png is the harbour storehouse of a medieval village builder game, watch-hut.png shows its military posts. Match store.png exactly: elevated 3/4 orthographic view showing front and right side, same angle, same warm sun from top left, same hand-painted storybook comic rendering, same dark brown ink outline weight, same honey-brown oak, same grey field stones, same blue-grey slate, same level of detail.
Object: the HARBOUR LOOKOUT TOWER that will stand directly beside this storehouse. It must say at first sight: knights keep guard here, this is a defended post. A slim square watchtower, about 2.3 times as high as wide: a solid base of grey field stones with a small iron-bound closed door, above it a strong braced oak timber frame with plaster panels and a narrow arrow slit, on top an OPEN projecting guard platform with a sturdy chest-high parapet of thick oak planks with battlements. On the front parapet hang two round blue steel-rimmed knight's shields, and crossed spears are fixed below them. The platform has NO roof and is completely EMPTY, its wooden floor can be seen a little behind the front parapet, so that the game can place its own animated knight there. A small iron fire basket (unlit) on the rear corner.
Transparent background, no ground, no water, no shadow on the ground, no people, no flag, no text. One single tower, centred, complete, with a small margin.
```
