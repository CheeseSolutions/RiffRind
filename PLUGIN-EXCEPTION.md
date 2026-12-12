# RiffRind plugin exception

RiffRind is licensed under the GNU General Public License, version 3 or (at your option) any later version
([LICENSE](LICENSE)). The copyright holders add the following permission under section 7 of the GPL.

## Additional permission under GNU GPL version 3 section 7

If you modify RiffRind, or any covered work, by linking or combining it with a **Plugin**, the licensors of RiffRind
grant you additional permission to convey the resulting work. Corresponding Source for such a combination need not
include the source code of the Plugin, and the Plugin may be distributed under terms of your choice, provided that
the Plugin meets the definition below.

A **Plugin** is a separately distributed work that RiffRind loads at run time and that communicates with RiffRind
only through one of these interfaces:

- the RiffRind plugin SDK (`RiffRind.Sdk`, licensed MIT), for in-process C# plugins;
- the CLAP plugin interface;
- the VST3 plugin interface.

A work that contains, or is derived from, any part of RiffRind other than `RiffRind.Sdk`, the plugin template or
the sample plugins is not a Plugin.

You may extend this exception to your version of RiffRind, but you are not obliged to do so. If you do not wish to
do so, delete this exception statement from your version.

## Files under other licenses
- `src/RiffRind.Sdk/`, `src/RiffRind.Sdk.Analyzers/`, `templates/riffrind-plugin/` and `samples/` are licensed
  **MIT** (the `LICENSE` file in each folder), so plugins built on them may use any license.
- `third_party/` keeps the licenses listed in [third_party/README.md](third_party/README.md).
