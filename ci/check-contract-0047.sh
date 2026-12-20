#!/usr/bin/env bash
# Verify the real Waylith 0.0.47 contracts that the reflection-only mod depends on.
# Runs in GitHub Actions; it is intentionally not a local compile/test entry point.
set -euo pipefail

root=${1:-.}
dlls="$root/dlls"
out="$root/out/contract"
tool=${ILSPYCMD:-"$root/.tools/ilspycmd"}

[ -s "$dlls/PortUI.dll" ] || { echo "ERROR: run ci/fetch-dlls.sh first" >&2; exit 1; }
[ -x "$tool" ] || { echo "ERROR: ilspycmd not found at $tool" >&2; exit 1; }
mkdir -p "$out"

fail() { echo "ERROR: $*" >&2; exit 1; }
require() { grep -Fq -- "$1" "$2" || fail "missing '$1' in $2"; }

decompile() {
  local type="$1" dll="$2" output="$3"
  "$tool" -t "$type" "$dlls/$dll" > "$out/$output"
  [ -s "$out/$output" ] || fail "decompiled $type is empty"
  echo "[contract] $type"
}

enum_member() {
  printf '%s\n' "$1" | grep -Eq "^[[:space:]]*$2,?$" \
    || fail "enum member '$2' missing"
}

decompile Ports1de.TouchSignal PortUI.dll TouchSignal.cs
decompile Ports1de.TouchGestureEngine PortUI.dll TouchGestureEngine.cs
decompile Ports1de.TouchContext PortUI.dll TouchContext.cs
decompile PortUI.MobileTouchInput PortUI.dll MobileTouchInput.cs
decompile PortUI.MobileSelectionController PortUI.dll MobileSelectionController.cs
decompile Ports1de.TextEditMailbox PortUI.dll TextEditMailbox.cs
decompile Ports1de.TextEditTarget PortUI.dll TextEditTarget.cs
decompile UnityEngine.InputSystem.InputSystem UnityStubs.dll InputSystem.cs
decompile RimWorldWaylith.WindowInputBridge RimWorld.dll WindowInputBridge.cs
decompile Verse.TooltipHandler Assembly-CSharp.dll TooltipHandler.cs
decompile RimWorldWaylith.Bootstrap RimWorld.dll Bootstrap.cs
decompile UnityStubs.ModLoadingHooks UnityStubs.dll ModLoadingHooks.cs
decompile Verse.FloatMenu Assembly-CSharp.dll FloatMenu.cs
decompile Verse.Window Assembly-CSharp.dll Window.cs
decompile Verse.WindowStack Assembly-CSharp.dll WindowStack.cs

# Preserve the real managed callers and references for the 0.0.47 touch chain.
# Large Assembly-CSharp is recorded as an assembly hit only; the touch UI lives in
# the smaller port assemblies, which are decompiled in full here.
mkdir -p "$out/Input-references"
: > "$out/Input.assemblies.txt"
for dll in "$dlls"/*.dll "$root"/ci/deps/*.dll; do
  name=$(basename "$dll")
  hit=0
  for token in TouchGestureEngine MobileTouchInput TouchSignal QueueMouseMove TextEditMailbox TextEditTarget; do
    LC_ALL=C grep -aqF "$token" "$dll" || continue
    printf '%s\t%s\n' "$name" "$token" >> "$out/Input.assemblies.txt"
    hit=1
  done
  [ "$hit" -eq 1 ] || continue
  case "$dll" in
    "$dlls"/Assembly-CSharp.dll) continue ;;
    "$dlls"/*.dll) ;;
    *) continue ;;
  esac
  project_dir=$(mktemp -d)
  "$tool" -p -o "$project_dir" "$dll" > "$out/${name}.project.log"
  if [ "$name" = 'PortUI.dll' ]; then
    # Preserve the touch-owned context-menu source. Both its window placement and
    # its click absorption are Waylith contracts that the touch fix has to repair.
    mkdir -p "$out/PortUI-context-menu"
    while IFS= read -r source; do
      rel=${source#"$project_dir"/}
      dest="$out/PortUI-context-menu/$(printf '%s' "$rel" | tr '/\\' '__')"
      cp "$source" "$dest"
    done < <(grep -RIl 'FloatMenuMap' "$project_dir")

    engine_file="$project_dir/Ports1de/TouchGestureEngine.cs"
    [ -s "$engine_file" ] || fail "PortUI.TouchGestureEngine source missing"
    if grep -RIl 'TouchGestureEngine' "$project_dir" | grep -vF "$engine_file" > "$out/TouchGestureEngine.callgraph.txt"; then
      fail "PortUI.TouchGestureEngine gained managed callers; revisit PointerPatches"
    fi
    printf '%s\n' 'PortUI.TouchGestureEngine: no managed references in PortUI.dll; pointer patches are N/A on 0.0.47' >> "$out/TouchGestureEngine.callgraph.txt"
    echo '[contract] PortUI.TouchGestureEngine has no managed caller'
    bridge_file="$project_dir/PortUI/NativeTextBridge.cs"
    [ -s "$bridge_file" ] || fail "PortUI.NativeTextBridge source missing"
    require 'mailbox.TryTake(' "$bridge_file"
    require 'mailbox.Begin(' "$bridge_file"
    require 'mailbox.Complete(' "$bridge_file"
    echo '[contract] NativeTextBridge drives TextEditMailbox'
    controls_file="$project_dir/PortUI/LegacyMobileControls.cs"
    [ -s "$controls_file" ] || fail "PortUI.LegacyMobileControls source missing"
    require 'MobileTouchInput.Process(' "$controls_file"
    require 'public static Rect[] UiRegions()' "$controls_file"
    require 'drawing.Add(new Rect(0f, (float)UI.screenHeight - 64f, UI.screenWidth, 64f));' "$controls_file"
    echo '[contract] LegacyMobileControls drives MobileTouchInput.Process'

# Failing regression: the ghost-toolbar fix must exist and be wired, otherwise the
# "another finger keeps pressing the screen" symptom regresses. Assert the real gates,
# not just file existence: TouchUiFixEnabled gating, ContextualActionToolbar Active gating,
# both designation postfixes, and the Cancel(deselect:false) cleanup wiring.
ghost_file="$root/mod/Source/GhostToolbarFix.cs"
[ -s "$ghost_file" ] || fail "GhostToolbarFix.cs missing - ghost toolbar fix not present"
require 'internal static void DesignateSingleCell_Postfix' "$ghost_file"
require 'internal static void DesignateMultiCell_Postfix' "$ghost_file"
require 'TouchFixSettingsMod.TouchUiFixEnabled' "$ghost_file"
require 'Refl.Prop(_toolbar, "Active")' "$ghost_file"
require '_mCancel.Invoke(null, new object[] { false })' "$ghost_file"
require 'ContextualActionToolbar' "$ghost_file"
grep -Fq 'typeof(GhostToolbarFix), "DesignateSingleCell_Postfix"' "$root/mod/Source/AgentTouchFixMod.cs" \
  || fail "GhostToolbarFix.DesignateSingleCell_Postfix is not wired into Bootstrap"
grep -Fq 'typeof(GhostToolbarFix), "DesignateMultiCell_Postfix"' "$root/mod/Source/AgentTouchFixMod.cs" \
  || fail "GhostToolbarFix.DesignateMultiCell_Postfix is not wired into Bootstrap"
if grep -Eq "SetValue|AccessTools.Field" "$ghost_file"; then fail "GhostToolbarFix must not write LegacyMobileControls preview fields (Apply bar would reopen)"; fi
echo '[contract] ghost toolbar fix present, gated, and wired'
  fi
  while IFS= read -r source; do
    rel=${source#"$project_dir"/}
    dest="$out/Input-references/${name}__$(printf '%s' "$rel" | tr '/\\' '__')"
    cp "$source" "$dest"
  done < <(grep -RIl -E 'TouchGestureEngine|MobileTouchInput|TouchSignal|QueueMouseMove|InputSystem\.ResetAllInput|TextEditMailbox|TextEditTarget' "$project_dir")
  rm -rf "$project_dir"
done

# FloatMenuMap is the menu PortUI opens for colonist orders, stuff selection and
# nested choices. Locate it from real metadata rather than guessing its assembly,
# then decompile the exact type so placement and input absorption are auditable.
mkdir -p "$out/context-menu"
menu_types=0
for dll_name in Assembly-CSharp.dll RimWorld.dll PortUI.dll; do
  dll="$dlls/$dll_name"
  [ -s "$dll" ] || continue
  while IFS= read -r type; do
    [ -n "$type" ] || continue
    safe=$(printf '%s' "$type" | tr '.+/' '___')
    dest="$out/context-menu/${dll_name}__${safe}.cs"
    if "$tool" -t "$type" "$dll" > "$dest" 2> "$dest.err"; then
      menu_types=$((menu_types + 1))
      echo "[contract] $type in $dll_name"
    else
      rm -f "$dest" "$dest.err"
    fi
  done < <("$tool" -l c "$dll" 2>/dev/null | grep 'FloatMenuMap' | grep -Eo '[A-Za-z0-9_.+`/]*FloatMenuMap[A-Za-z0-9_.+`/]*' | sort -u || true)
done
[ "$menu_types" -gt 0 ] || fail "FloatMenuMap type not found in the 0.0.47 runtime assemblies"

menu_file=$(find "$out/context-menu" -type f -name '*__Verse_FloatMenuMap.cs' -print -quit)
[ -s "$menu_file" ] || fail "Verse.FloatMenuMap source missing"
require 'public class FloatMenuMap : FloatMenu' "$menu_file"
require 'public FloatMenuMap(List<FloatMenuOption> options, string title, Vector3 clickPos)' "$menu_file"
require 'public override void PreOptionChosen(FloatMenuOption opt)' "$menu_file"
require 'base.PreOptionChosen(opt);' "$menu_file"

require 'protected override void SetInitialSizeAndPosition()' "$out/FloatMenu.cs"
require 'UI.MousePositionOnUIInverted + InitialPositionShift' "$out/FloatMenu.cs"
require 'public bool vanishIfMouseDistant = true;' "$out/FloatMenu.cs"
require 'public virtual void PreOptionChosen(FloatMenuOption opt)' "$out/FloatMenu.cs"
require 'public void Cancel()' "$out/FloatMenu.cs"
require 'closeOnClickedOutside = true;' "$out/FloatMenu.cs"
require 'public Rect windowRect;' "$out/Window.cs"
require 'public void WindowStackOnGUI()' "$out/WindowStack.cs"
require 'public bool absorbInputAroundWindow;' "$out/Window.cs"
require 'internal static void Process(bool enabled)' "$out/MobileTouchInput.cs"
require 'Find.WindowStack.Windows.Any((Window w) => w.absorbInputAroundWindow)' "$out/MobileTouchInput.cs"
barrier_count=$(grep -Fc 'Find.WindowStack.Windows.Any((Window w) => w.absorbInputAroundWindow)' "$out/MobileTouchInput.cs")
[ "$barrier_count" -eq 1 ] || fail "MobileTouchInput.Process input barrier count=$barrier_count (expected 1)"
require 'new Vector2(touchCommand.X / Prefs.UIScale, ((float)Screen.height - touchCommand.Y) / Prefs.UIScale)' "$out/MobileTouchInput.cs"
require 'new FloatMenuMap(options2, title, vector)' "$out/MobileSelectionController.cs"
echo '[contract] FloatMenuMap placement and PortUI input-barrier contracts OK'

sort -u "$out/Input.assemblies.txt" -o "$out/Input.assemblies.txt"
cat "$out/Input.assemblies.txt"
[ -n "$(ls -A "$out/Input-references")" ] || fail "no input references found"

require 'PrepatcherCompat.Install();' "$out/Bootstrap.cs"
require 'new Action(Injection.ApplyPendingAtFrameBoundary)' "$out/Bootstrap.cs"
require 'ModLoadingHooks.AfterAssembliesLoaded = PrepatcherCompat.ProcessModAssemblies;' "$out/Bootstrap.cs"
require 'public static Action<IReadOnlyList<Assembly>> AfterAssembliesLoaded;' "$out/ModLoadingHooks.cs"

signal_block=$(sed -n '/internal enum TouchSignal/,/^}/p' "$out/TouchSignal.cs")
[ -n "$signal_block" ] || fail "TouchSignal enum block not found"
for name in Cursor Tap DoubleTap Context DragBegin DragMove DragEnd Pan Scroll Haptic Pause CyclePawn ToolBegin ToolMove ToolEnd ToolCancel Wheel; do
  enum_member "$signal_block" "$name"
done

state_block=$(sed -n '/private enum State/,/^[[:space:]]*}/p' "$out/TouchGestureEngine.cs")
[ -n "$state_block" ] || fail "TouchGestureEngine.State block not found"
for name in Idle Pending Held EdgeSwipe Pan Scroll Drag Tool Two Ignore; do
  enum_member "$state_block" "$name"
done

signatures=(
  'public void Down(float px, float py, long time, TouchContext current)'
  'public void Move(float px, float py, long time)'
  'public void Up(float px, float py, long time)'
  'public void SecondDown(float ax, float ay, float bx, float by, long time, bool touchesUi)'
  'public void SecondUp(long time)'
  'public void Cancel()'
)
for sig in "${signatures[@]}"; do
  require "$sig" "$out/TouchGestureEngine.cs"
done
require 'Send(TouchSignal.Cursor, px, py)' "$out/TouchGestureEngine.cs"
require 'Send(TouchSignal.Pan, num, num2)' "$out/TouchGestureEngine.cs"
require 'Send(TouchSignal.Scroll, num, num2)' "$out/TouchGestureEngine.cs"

require 'public static bool Enqueue(int signal, float x, float y)' "$out/MobileTouchInput.cs"
require 'new TouchCommand((TouchSignal)signal, x, y)' "$out/MobileTouchInput.cs"
require 'public static List<object> Candidates(Vector3 position)' "$out/MobileSelectionController.cs"
require 'public static void Tap(Vector3 position, bool longPress = false, bool selectOnly = false)' "$out/MobileSelectionController.cs"

require 'public static void QueueMouseMove(Vector2 position)' "$out/InputSystem.cs"

require 'public override void OnFocusChanged(IWindow window, bool focused)' "$out/WindowInputBridge.cs"
require 'InputSystem.ResetAllInput();' "$out/WindowInputBridge.cs"

require 'public bool TryTake(TextEditTarget field, long now, out string text)' "$out/TextEditMailbox.cs"
fields=(
  'private long expires;'
  'private bool hasPending;'
  'private TextEditTarget target;'
  'private string pending;'
)
for field in "${fields[@]}"; do
  require "$field" "$out/TextEditMailbox.cs"
done

for prop in Window Control X Y Width Height; do
  grep -Eq "\b${prop}\b" "$out/TextEditTarget.cs" \
    || fail "TextEditTarget.$prop missing"
done

tip_count=$(grep -Ec 'public static void TipRegion\(' "$out/TooltipHandler.cs")
key_count=$(grep -Ec 'public static void TipRegionByKey\(' "$out/TooltipHandler.cs")
[ "$tip_count" -eq 2 ] || fail "TooltipHandler.TipRegion count=$tip_count (expected 2)"
[ "$key_count" -eq 4 ] || fail "TooltipHandler.TipRegionByKey count=$key_count (expected 4)"

echo "[contract] all Waylith 0.0.47 touch contracts OK"
