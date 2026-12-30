# RFC-0001: One panel for what is the character's own

Status: accepted. Issue: [#69](https://github.com/ds-shard/dss-client/issues/69).

## The problem

Each of the client's windows stands for itself: its own key, its own art, its own way to be closed, and no
way from one to the next. What the shard added came through words (`[labirinto`) and menus of its own.
There is nothing to find by looking, and some of it cannot be done with the keyboard, or not with the mouse.

## The decision

1. **One panel with pages.** A rail with all of them is always in sight, each with its key. A key goes
   straight to its page, Ctrl+Tab to the next, Escape back and then out. It opens where it was left.
   **A page can leave it for a window of its own**, as two pages side by side are at times what one needs.
   The map does from the start: one looks at it while doing something else, so its key must not take the
   player out of another page. Windows stick to each other and to the edges of the screen.
2. **What stands beside the character's things is a window**: a chest, a shop, a trade. So one can drag from
   one to the other.
3. **It takes the place of the client's windows, through one hook.** Every one of those comes to the screen
   through `UIManager.Add`, so asking there covers keys, the bar at the top, macros and the shard. Each
   page says which it takes, so pages come one by one, and `--no-panel` brings all of the old ones back.
   Under `--agent` and on a touch screen it is off: both read or draw the client's own.
4. **The client's art, today's manners.** The look is GUO's style for its Godot cards. What is new is how it
   behaves: search, hints at the foot, tips, drag and drop, the same keys everywhere.
5. **Drawn as a `ShardPane`**: a viewport that is handed its events. The world goes on under it, and the one
   ring of the keyboard goes over it as over every other window.
6. **Pictures without a hand.** `tools/dss_ui` draws any page with sample data in seconds, and plays it on a
   throwaway shard. A page is a model that is checked without the engine, and a view that is looked at.

## What was left aside

- **Every page in a window of its own from the start**: it is what the classic client does, and the screen is
  full before one has found anything. The panel stays the one place where all of it is.
- **A page in the panel and in a window at once**: there is one of each page, so one never wonders which of two
  is right.
- **Each window in a new coat**: it leaves the problem, which is getting from one to another.
- **Buttons that speak the shard's commands**: people nearby hear them, and dss RFC-0052 rejects it. What needs
  the shard goes through its context menus and capabilities.
- **A scene file per page**: the pieces are few and drawn from client art that exists only at run time, so
  they are made in code, and one file has both the piece and why it is so.

## What it costs

The client's window is still made, and thrown away unseen, when something other than our own key asks for it.
A page reads the world four times a second, since the client tells nobody when something in it changes.
