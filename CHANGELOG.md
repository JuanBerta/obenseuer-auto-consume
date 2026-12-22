# Changelog

## 1.5.0
- New: food variety. Eating or drinking something now makes the recently-used mood penalty wear off your other foods and drinks, so variety brings the mood back faster. Works for things consumed by hand too. Switch it off in the panel; set how strong it is with Variety > Strength in the config.
- New pick mode: Keep expectations. It uses items that hold your expectation level where it is, taking the plainest one that does so to save the nicer ones. Items that lower it (and unhappy items) are only used when there is nothing else, after looking in the backpack and the bank.

## 1.4.1
- Expectations goal Lower now works with Pick set to Happiest: the goal wins, so unhappy items are used.
- Expectations goal Raise (with "Also top up before the limit" on) now uses nice mood items even while you feel fine. Before, they were only used when you were depressed. This goes through nice items faster; switch the Mood need off to keep them.

## 1.4.0
- Pick Happiest and the Expectations goal Raise now wait for the best option: if a happier item is in the backpack or the bank, it is fetched into the inventory and used instead of a worse one you are carrying (only when the need is at its limit).
- With Happiest or Raise, items that make you unhappy (rated "bad" or worse in the game's tooltip) are never used, and with Raise neither are items that would lower your expectation level. Change the pick mode to use them. This applies to the inventory, the backpack and the bank.

## 1.3.0
- Coffee safety: an energy item (coffee, energy drinks) is never used if it would fill the rest bar past 100, counting what earlier coffee is still adding, and never while an earlier one is still kicking in. In the game, too much caffeine costs health. Nothing switches this rule off, not even StayAwake.
- New needs, off by default (switch them on in the panel): Bleeding (bandages), Health (healing items), Mood (nice items when depression is high) and Radiation (the drinks that clear radiation; in this game these are strong alcohol, used only while blood alcohol is under RadiationMaxAlcohol, 50).
- New [Lists]: NeverUse and UseFirst, item names separated by ;. Never-used items are skipped everywhere (inventory, backpack, bank); UseFirst items beat every other rule.
- New pick modes: Cheapest (lowest value first, keeps valuables) and LowestQuality (worst quality first, keeps the good ones to sell).
- The Energy settings (prefer energy food and drinks, stay awake) are in the inventory panel now.

## 1.2.0
- New [Energy] settings. PreferEnergyFoodAndDrinks (on): when your rest bar is at or below PreferEnergyBelow (70), food and drinks that also give rest (coffee, energy drinks...) are picked first for hunger and thirst.
- StayAwake (on): postpones sleep. When the rest bar drops to StayAwakeBelow (8), something that gives rest is used even if the Rest need is off or it would overfill the bar, from the inventory, backpack or bank, so you do not pass out.

## 1.1.0
- New: Expectations goal (Raise / Lower / Off, in the inventory panel and under [Expectations] in the config). Raise uses the items that push your expectation level up the most (the nicest ones) until it is at its maximum; Lower uses the ones that push it down the most (the worst ones) until it is at its minimum. These are the MAX_EXPECTATIONS and MIN_EXPECTATIONS achievements. While a goal is set it overrides the Pick setting.
- Each item only moves the level a little, so with a goal set (UseExtraItems, on) food, drink and hygiene items are also used before the usual limit, whenever the bar is at or below TopUpBelow (85) and the item pulls the level toward the goal. NeverOverfillNeeds still applies. Cravings and substances are not topped up.
- The panel shows your current expectation level.
- Order of use made explicit: inventory and backpack first, then the Bank Inventory bank, and the bank only for a real need (never for a top-up).
- Fixed: backpack items are used before the bank even when the game gives no slot data for them (they were skipped and the bank was used instead). One unit is moved into your inventory first, then used.

## 1.0.4
- New: NeverOverfillNeeds (Safety, on by default). Auto Consume never uses an item that would take a need bar past 100 (satiety, hydration, rest or cleanliness). Eating or drinking past 100 spills into your bladder and bowels, so it now picks a smaller item or waits until there is room. Every bar the item touches counts, not only the one being served.

## 1.0.3
- New: when nothing suitable is in your inventory or backpack, Auto Consume takes one item from the Bank Inventory mod's bank and uses it (UseBankInventory, on by default).

## 1.0.2
- Fix: the check for witnesses used the game's own Witness.IsWitnessed, which also reports a crime to whoever sees you. It now only looks (line of sight of people and cameras) and never triggers anything. Used before relieving the bladder into a bottle and before using stolen goods.

## 1.0.1
- New: UseStolenItems (Safety, on by default). Items that belong to somebody else in your inventory or backpack (stolen goods) are used like any other. Off = they are never used. StolenOnlyWhenUnwitnessed (on by default): they are only used while nobody can see you, because using them in front of a witness is a crime.

## 1.0.0
- First release.
