namespace DeckIsland.Core;

// The screen edge DeckIsland Dock sits on.
public enum DockEdge { Bottom, Top }
// What the dock does to the Windows taskbar while it runs: auto-hide it, hide it completely, or leave it alone.
public enum DockTaskbarMode { AutoHide, Hide, Leave }
// The screens the dock is on: the main one, or each its own.
public enum DockDisplays { Main, All }
// What marks an open app: a dot, a larger dot, or a line under it.
public enum DockIndicator { Dot, LargeDot, Line }
