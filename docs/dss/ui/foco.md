# The thing in focus, its deeds and item tips

What is in focus, and which keys choose it, is in [the guide](../client.md#the-thing-in-focus). This page
is about the three things the player reads: the card, the list and the tip.

## The card

It stands over the thing, or beside it when there is no room above, and always whole on the screen.

- **The name**, whole, in as many lines as it takes.
- **What somebody is to you**, in a word and not by colour alone: *inocente*, *aliado*, *pode ser atacado*,
  *criminoso*, *inimigo*, *assassino*, *invulnerável*. Their life is there once they are hurt, as a part of
  a hundred, for that is all the shard sends.
- **What the shard says of it**, once you point at it or pick it.
- **What the keys do**: E for the first deed, F for how many more there are. With a target to choose, it is
  E to choose, Space for yourself and Escape to give up.

The card goes away while the list of the same thing is open.

## The list of deeds

F opens it for what is in focus, and a right click for an item in the bag. On a shard with menus a click
opens it too, for who was clicked.

- **By keyboard:** arrows and Enter, or the number of the line. F or Escape closes the list and nothing else.
- **By mouse:** a click on a line; the wheel goes down a long list; a press elsewhere closes it. E does the
  first deed, unless the keyboard is in the list already.
- **What the lines say:** *anda até lá* when you walk there first, *é um ataque* when it is one and the name
  does not say so, *agora não* when it cannot be done now. The shard does not say what is missing, so the
  list does not guess. Asking for such a deed by its number says so and leaves the list open.
- **It goes away with its thing.** When it is taken or no longer in sight, the list closes.

A shard that sends menus (dss#451) names the deeds in its own words. With any other shard the list has what
the client knows by itself: *Usar*, *Olhar*, *Atacar*.

## The tip of an item

The name comes first, in bold, then the shard's lines in the order and with the capitals it sent them. Long
lines wrap, and the tip is never under the pointer or off the screen. It keeps out of the way while a list
is open. A shard without tooltips gets the plain name.

## For whoever changes it

`Focus/FocusModel.cs` decides the words and `Ui/Kit/TipModel.cs` the places; both are checked by
`tools/dss_tests/Ui/FocusTests.cs`. `run.py cards --page foco` draws the cases that look bad, and
`run.py play --page foco` plays it. Play it against a shard with menus and against one without.
