# Mana Forge stock and level VIII research

The war mage’s corpse rules pick up usable Mana Forge keys and selected research materials during existing hunts and quest fights, subject to the usual loot and carrying limits. Town sale, field make-room, storage and salvage use the same held-item protection. Monty’s Golden Chest prioritizes actual Mana Forge keys when one appears and logs the held GUID and observed charge count.

The standard key `38456` and the Braced through Reinforced keys `38917`–`38920` share the `keychestmfk` lock code and start at one through five charges. Gear reports charges from the held instance. Monty’s chest `9460` has a separate possible standard-key roll alongside tier 6 treasure. The Mana Forge Magic Chest `38445` and the Society Researcher’s Chest `38312` both use tier 7 treasure profile `1003`. The Society lock requires a different key family. ACE’s tier 7 and tier 8 spell-component rolls can produce quills, inks and glyphs.

## Research stock

| Spell | Quill | Ink | Glyph | Inscription |
| --- | --- | --- | --- | ---: |
| War Magic Mastery Self | Introspection | Formation | War Magic | 37980 |
| Focus Self | Introspection | Formation | Focus | 37787 |
| Magic Resistance Self | Introspection | Formation | Magic Defense | 38762 |
| Heal Self | Introspection | Formation | Health | 37805 |
| Flame Bolt | Infliction | Direction | Flame | 37777 |
| Fire Vulnerability Other | Infliction | Conveyance | Flame | 37757 |

Each recipe starts with one Mana Scarab `37155`. An infused or prepared quill carries earlier ingredients forward, and the matching inscription completes the recipe chain. The reserve includes these intermediates and finished inscriptions. Mana Scarabs also supply the existing cast and restock rules once she learns a spell that burns them.

The Gear page’s **Level VIII research** section reads the current packs and spellbook. It shows the remaining ingredients for each spell from its most advanced held stage, immediately available inscriptions and learned spells. Each row checks one spell independently. A single Glyph of Flame can make Flame Bolt or Fire Vulnerability Other. Key use, crafting, learning and travel are separate decisions. A materials-ready row reports ingredients and intermediates only.

The identities, recipe chains and chest profiles are checked against the pinned ACE world SQL. A world generator row establishes a possible roll. Drop frequency and live receipt remain unmeasured.
