// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using GUO.Dss.Keys;
using GUO.Dss.Ui.Kit;
using GUO.Game;
using GUO.Game.UI.Gumps;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// A page of the panel (<see cref="GamePanel"/>). There is one of each, made with the client, and its
    /// controls are made anew every time the panel opens: what the player looked for or left open belongs in
    /// fields that are no controls.
    /// </summary>
    /// <remarks>
    /// A page shows its model and nothing else. <see cref="Read"/> fills the model from the world,
    /// <see cref="Sample"/> with things made up, for <c>tools/dss_ui</c> to draw the page without a shard,
    /// and <see cref="Fill"/> puts the model on the page. The model is a class of its own, without Godot,
    /// named <c>...Model.cs</c>: that is how <c>tools/dss_tests</c> finds it.
    /// </remarks>
    internal abstract class PanelPage
    {
        protected PanelPage(PageId id) => Id = id;

        public PageId Id { get; }

        /// <summary>Whether it is the one the player looks at.</summary>
        protected bool Shown => GamePanel.Shows(Id);

        // --- which key and which window of the client's it stands for ----------------------------------

        /// <summary>Whether it takes the place of what the client has. Until then its keys open that.</summary>
        public virtual bool Ready => true;

        /// <summary>Whether a key that is about it (<see cref="PanelMap.Of"/>) opens it, and not what the key opened before.</summary>
        public virtual bool Answers(KeyAction action) => Ready;

        /// <summary>Whether it shows just now what a key asks for: then the key closes the panel.</summary>
        public virtual bool Shows(KeyAction action) => true;

        /// <summary>Goes to the part of it that a key asks for, before it is shown.</summary>
        public virtual void Turn(KeyAction action) { }

        /// <summary>Whether it shows what this window of the client's would, so that it opens in its place.</summary>
        public virtual bool Takes(Gump classic) => false;

        /// <summary>Opens the client's own window for the same thing (<see cref="ClassicWindows.Open"/>).</summary>
        public virtual void OpenClassic(World world) { }

        // --- what it is made of --------------------------------------------------------------------------

        /// <summary>Makes its controls. What it gives fills the page.</summary>
        public abstract Control Build();

        /// <summary>How wide the page's scroll is, in art pixels, when it stands beside something (<see cref="Beside"/>).</summary>
        public virtual int SheetWidth => 376;

        /// <summary>
        /// A thing of its own between the rail and the page's scroll, as the person beside what is said of them;
        /// or null. It has to go into <paramref name="room"/>, in art pixels, of which each is
        /// <paramref name="scale"/> pixels of the screen.
        /// </summary>
        public virtual Control Beside(Vector2 room, int scale) => null;

        /// <summary>
        /// Whether it is written in an open <see cref="Kit.Book"/> and not on a scroll. What goes over both of its
        /// pages, as its head and all it is made of, is then a <see cref="Spread"/>.
        /// </summary>
        public virtual bool InBook => false;

        /// <summary>The bookmarks of its book, for the parts it has; or null.</summary>
        public virtual PartTabs Marks() => null;

        /// <summary>How wide it is, in art pixels, before it is filled and when the player changes that: a narrow page leaves out what can wait.</summary>
        public virtual void Fit(float wide) { }

        /// <summary>What stands beside its name at the top, such as the search and the order; or null.</summary>
        public virtual Control Head() => null;

        /// <summary>
        /// All that answers to the mouse, those that are not on the screen just now too. A press on anything
        /// else drags the window, and the keyboard only goes to these.
        /// </summary>
        public abstract IEnumerable<Control> Controls { get; }

        /// <summary>The field to search it with: Ctrl+F goes there.</summary>
        public virtual LineEdit Search => null;

        /// <summary>Where the keyboard begins; null for the first control as one reads them.</summary>
        public virtual Control Start => null;

        /// <summary>Where an arrow takes the keyboard from a control; null for the nearest one that way.</summary>
        public virtual Control Toward(Control from, int dx, int dy) => null;

        /// <summary>The keyboard stands on a control of it now.</summary>
        public virtual void Stood(Control on) { }

        /// <summary>The keys that do something here, and what: they stand at the foot of the panel.</summary>
        public virtual IEnumerable<(string Key, string Does)> Hints => Enumerable.Empty<(string, string)>();

        // --- what it shows -------------------------------------------------------------------------------

        /// <summary>Fills its model from the world. It is asked when it opens and four times a second while it is seen.</summary>
        public virtual void Read(World world) { }

        /// <summary>Fills its model with things made up, for a picture without a shard. Every case that can look bad belongs in it.</summary>
        public virtual void Sample() { }

        /// <summary>Puts its model on the page. It comes after every <see cref="Read"/>, so it has to be cheap when nothing changed.</summary>
        public abstract void Fill();

        // --- what the player does ------------------------------------------------------------------------

        /// <summary>Escape: goes back a step inside the page. False when there is none, and the panel closes.</summary>
        public virtual bool Back() => false;

        /// <summary>A right-click on a control of it, or null beside them. False closes the panel.</summary>
        public virtual bool RightClicked(Control on) => false;

        /// <summary>What the player holds (<see cref="Hand"/>) is let go over it. False gives it back.</summary>
        public virtual bool Dropped(Control on) => false;

        /// <summary>A key, named as in <see cref="KeyMap"/>, while the keyboard is in the panel. False leaves it to the game.</summary>
        public virtual bool Key(string key, bool shift, bool echo) => false;

        /// <summary>The panel closed, and its controls with it.</summary>
        public virtual void Closed() { }
    }

    /// <summary>A page that is still to be made: it says so, and opens what the client has.</summary>
    internal abstract class PageToCome : PanelPage
    {
        private Button _classic;

        protected PageToCome(PageId id) : base(id) { }

        public override bool Ready => false;

        /// <summary>What the button says.</summary>
        protected virtual string Opens => "Abrir a janela de sempre";

        public override IEnumerable<Control> Controls => new Control[] { _classic };

        public override Control Build()
        {
            VBoxContainer page = Parts.Empty("Esta página ainda está sendo feita.", "Por enquanto, o que ela vai mostrar está na janela de sempre.");
            _classic = Parts.Press(Opens, () => ClassicWindows.Open(this), 220);
            _classic.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            page.AddChild(_classic);
            return Parts.Sheet(page);
        }

        public override void Fill() { }
    }
}
