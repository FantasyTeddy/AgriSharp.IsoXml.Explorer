# Example data

Writes the examples of ISOXML Explorer as files, e.g. for other tools. The app builds the same examples in the browser,
from `src/AgriSharp.IsoXml.Explorer.Examples`. Run this in the repository's root folder:

```shell
dotnet run --project tools/AgriSharp.IsoXml.Explorer.ExampleData
```

It writes to `artifacts/example-data`, or to a folder given after `--`:

- **`example.zip`** and the folder **`example`**: ISOXML version 4.3 without any problems.
  - Two customers with a farm each, two workers, and products including a tank mix.
  - Five partfields with boundaries, some with holes, lines, points and a guidance pattern. They are in an external
    file, as many exports keep them.
  - A tractor, a sprayer and a combine harvester.
  - Five tasks, with a grid of zones, a grid of rates and five TimeLogs between them, three of them of a harvest.
  - Coded comments and a link list.
- **`example-v3.zip`**: the same data converted to version 3 by the library, which removes what only version 4 defines.
- **`example-problems.zip`**: the same data with deliberate problems, and with content the standard does not define, as
  proprietary extensions add it. Loading reports all of them but one: a partfield's stated area, a fifth larger than its
  boundary, which only validating reports. One task is a template, which version 3 does not define, so converting this
  set to version 3 is refused.
- **`example-large.zip`**, only with `-- --large`: thousands of partfields and tasks and 15,000 problems, for checking
  how the app copes with large data.

The tool checks that loading and validating the sets, and converting them to version 3, report what they are meant to
show, and fails otherwise. Of the large set it checks only the number of problems.

All names, places and values are made up. The fields lie by Arreskov lake on Funen, Denmark, drawn by eye between woods
and field paths; they are not real fields.
