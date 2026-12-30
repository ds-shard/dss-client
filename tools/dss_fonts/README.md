# dss_fonts

Makes the client's five fonts (`godot/GUO/src/Dss/Text/fonts/`) from the three open families they come
from. Run it only to change them; the results are in the repository.

```bash
python3 tools/dss_fonts/build.py GOTHIC.ttf SANS-MEDIUM.ttf SANS-BOLD.ttf SPEECH.ttf
```

- It needs `fontTools`.
- GOTHIC is the variable font of Grenze Gotisch, the two SANS are Alegreya Sans in Medium and Bold, and
  SPEECH is Almendra Bold, all as [google/fonts](https://github.com/google/fonts) has them
  (`ofl/grenzegotisch`, `ofl/alegreyasans`, `ofl/almendra`).
- It stops when a font cannot write Portuguese, and when the figures of the first three are not all of
  one width.
- Almendra's name is reserved for the original, and none of the results is one, so they are named for
  what they write: DSS Title, Display, Text, Bold and Speech. The credits and the license are in `OFL.txt`, beside them.

`res://src/Dss/Text/LettersProbe.tscn` checks what the client makes of them; its file says how to run it.
