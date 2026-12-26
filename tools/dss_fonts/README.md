# dss_fonts

Makes the client's four fonts (`godot/GUO/src/Dss/Text/fonts/`) from the two open fonts they come
from. Run it only to change them; the results are in the repository.

```bash
python3 tools/dss_fonts/build.py BLACKLETTER.ttf FRAKTUR.ttf
```

- It needs `fontTools`.
- BLACKLETTER is the variable font of Grenze Gotisch, FRAKTUR is UnifrakturMaguntia, both as
  [google/fonts](https://github.com/google/fonts) has them (`ofl/grenzegotisch`,
  `ofl/unifrakturmaguntia`).
- It stops when a font cannot write Portuguese.
- The license of both asks for other names on changed copies, so the results are named for what they
  write: DSS Text, Bold, Title and Display. The credits and the license are in `OFL.txt`, beside them.

`res://src/Dss/Text/LettersProbe.tscn` checks what the client makes of them; its file says how to run it.
