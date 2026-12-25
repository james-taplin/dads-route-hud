YET ANOTHER HUD
===============

Yet Another HUD is a mod for Derail Valley. It shows data about your
train and about the track ahead.

The HUD has three parts:

  DRIVING METRICS  Speed, controls, brakes, power, grade and more.
  ROUTE            A graph and a list of the track ahead, up to 50 km.
                   It shows signals, speed limits, switches, grades
                   and station tracks.
  TRAIN DETAILS    The length and mass of your train. It can also show
                   a list of the cars.

You can keep all parts in one window. You can also put each part in
its own window.


INSTALLATION
------------

1. Install Unity Mod Manager (UMM) for Derail Valley.
2. Close the game.
3. Open UMM.
4. Drag this ZIP file into the Mods tab.
5. Start the game.

To update, do the same steps. The mod keeps your settings.

NOTE: The mod folder is "DadsRouteHUD". This is correct.


OPEN THE SETTINGS
-----------------

1. Push Ctrl+F10 to open UMM.
2. Select the Mods tab.
3. Click "Yet Another HUD".

The HUD saves your changes automatically. The wiki gives a description
of each setting:

  https://github.com/james-taplin/dads-route-hud/wiki


USE THE WINDOWS
---------------

You must have the game cursor to use the windows.

- To move a window, drag its header.
- To change the size of a window, drag its lower-right corner.
- To put the route in its own window, click "Detach route".
- To put the metrics in their own window, click "Detach metrics".
- To put a part back in the HUD, click "Attach".
- To set how far ahead the HUD looks, use the "Route range" box at the
  top of the settings.

If a window goes off the screen, click "Reset all window positions and
sizes" in the settings.


READ THE ROUTE LIST
-------------------

Each row shows a distance and an event. The colour shows the type:

  White           Station track
  Slate           Track with no name
  Sky blue        Speed limit
  Sand            Grade ("Up" or "Down")
  Purple          Switch, with the road that it is set for
  Coral           Trailing switch that is set against you
  Red/yellow/green  Signal aspect
  Dim             Event that faces the other direction

The speed numbers on the graph compare your speed with each sign:

  Green   Your speed is at or below the limit.
  Yellow  Your speed is up to 5 km/h above the limit.
  Red     Your speed is more than 5 km/h above the limit.
  Grey    The HUD cannot read your speed.

The other boards on the graph show these events:

  S        Signal
  < ^ >    Switch: left, ahead or right
  J        Other switch
  %        Grade
  T        Station track or other track
  V        Speed sign for the other direction
  V?       Speed sign that the HUD cannot read
  ?        Other sign
  +3       Three more events that do not fit

On the graph, green boxes are your train. Orange boxes are other cars
on your route.

CAUTION: If no orange boxes show, the line is possibly not clear. The
HUD cannot see trains that the game has not loaded.

If the route is shorter than the look-ahead, read the line below
the route list. The track possibly ends, makes a loop, or is not mapped
yet.


OPTIONAL MODS
-------------

The HUD does not need other mods. If these mods are installed, the HUD
uses their data:

  DVSignals            Signal names and aspects
  AI Traffic           Blocks that AI trains reserve
  DoubleTrack          Signs on DoubleTrack lines
  Dad's Route Manager  A line in the main HUD with your planned
                       destination

The HUD only reads this data. It does not change signals, switches or
reservations.


PROBLEMS
--------

1. Turn on "Enable logging" at the bottom of the settings.
2. Do the steps again that cause the problem.
3. Open an issue at:
   https://github.com/james-taplin/dads-route-hud/issues
4. Attach your Player.log file.


LICENCE
-------

This mod is free software under the MIT licence. Refer to LICENSE,
CREDITS.txt and THIRD_PARTY_NOTICES.txt.
