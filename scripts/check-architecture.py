"""Guard the approved dependency direction without additional packages."""
from pathlib import Path
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]
expected = {
    "Khabarwa.Domain": set(),
    "Khabarwa.Application": {"Khabarwa.Domain"},
    "Khabarwa.Infrastructure": {"Khabarwa.Domain", "Khabarwa.Application"},
    "Khabarwa.Api": {"Khabarwa.Application", "Khabarwa.Infrastructure"},
    "Khabarwa.UI": {"Khabarwa.Application"},
}
for name, allowed in expected.items():
    project = root / "src" / name / (name + ".csproj")
    xml = ET.parse(project).getroot()
    actual = {Path(x.attrib["Include"].replace(chr(92), "/")).stem
              for x in xml.iter("ProjectReference")}
    if actual != allowed:
        raise SystemExit(f"{name}: unexpected project dependencies {actual}; expected {allowed}")
    for package in xml.iter("PackageReference"):
        if "mediatr" in package.attrib.get("Include", "").lower():
            raise SystemExit(f"{name}: MediatR is outside the approved architecture")
print("Approved project dependency direction verified.")
