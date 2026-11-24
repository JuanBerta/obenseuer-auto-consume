# Changelog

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
