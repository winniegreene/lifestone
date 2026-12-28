# Sir Bellas and the blank augmentation gem

The command-only quest is `bellas-augmentation-gem`. It requires level 125 and the Holtburg home lifestone. The route returns with one additional Blank Augmentation Gem and leaves the augmentation choice and XP purchase to the player.

1. If realm access is missing and the pack has no Insatiable Eater Jaw, take the Town Network to Eastwatch and enter Insatiable Vault. The four jaw-dropping Eaters at the bottom use WCID 28848. The required lower jaw is 28719.
2. Take the jaw to Fiun Rehlyun at the Fiun Outpost. Continue after the server confirms `AugmentationProvingGroundAccess` and the jaw leaves the pack.
3. Enter the Upper, Lower and Main levels of the Augmentation Realm from Eastwatch. Each portal is checked against its destination landblock. When the Upper portal reports expired access, the quest tries one fresh jaw hand-in.
4. Defeat Sir Bellas and collect a Blank Augmentation Gem, WCID 29295. The quest checks an increase in the inventory count and a new `AugmentationBlankGemAcquired` solve. It checks realm access again because ACE can erase it on pickup.
5. The quest saves the six-day timer before recalling home. A saved pickup checkpoint can confirm the gem and stamp after an interruption. If the stamp advanced and the gem is missing, the quest returns home and reports the missing item for review.

The six-day client timer starts when the pickup is verified. ACE still enforces its own pickup timer. If ACE refuses the pickup with a remaining time, the quest saves that time locally. A previously held stamp alone has no timestamp in the current client tool reply.

The production planner finds all three vault drops and the 30 m Main Level drop at Run and Jump 200 in the retail DATs. Vault navigation can skip the trip when the lower jaw is already carried. The Main Level walk goes to the landing beside the Surface portal and then to Sir Bellas's doorway. The movement runner checks the character's health before attempting damaging falls. Live navigation, survival of the falls and combat against level-750 Sir Bellas remain unverified.

On the Lower Level the first two drops lead to `0x007D01DD`. Walk beneath the bridge, then turn west to the ramp in `0x007D0192`. Two flights reach the upper landing at `0x007D01C1`, six metres above the corridor. The offline player walked both flights using the DAT collision geometry. The planner connects the landing to the Pit Short portal. A failed crossing returns home and leaves any earned access intact. The route only hands in another jaw when the stamp is missing or the server explicitly reports that it expired.

Portal and creature coordinates come from the pinned ACE World v0.9.296 data.

The Upper Level portal stands on a summit separated from the Eastwatch walking route. The command walks to the west ridge at `0x42F60029` and uses a short running jump to `0x42F60031`, then walks to the portal. This crossing requires the default ghost pilot. In the retail DATs, the terrain planner connects the walks on both sides and the fixed-step movement runner lands the jump at Run/Jump 103/178 and 200/200. The runner checks the jump on a ghost of the character before issuing movement. A failed or unconfirmed landing stops before the portal and preserves the access stamp.
