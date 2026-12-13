#!/bin/bash
# Lighting/grade tour (offscreen, silent). Usage: Tools/look/tour.sh [build|nobuild] [cfg.json ...]
# Writes Recordings/looktour/<cfg>_<view>_<fl|nofl>.jpg and NBLOOKSTAT lines (mean/p5/med/p95/R-B per frame).
cd /home/salokhiddin/Документы/RecursiveImprovement; R=$PWD/Recordings; U=/home/salokhiddin/Unity/Hub/Editor/6000.3.25f1/Editor/Unity
export __NV_PRIME_RENDER_OFFLOAD=1 __GLX_VENDOR_LIBRARY_NAME=nvidia
export PULSE_SERVER=none SDL_AUDIODRIVER=dummy AUDIODEV=null ALSA_CONFIG_PATH=$PWD/Tools/media/asound_null.conf
mode=${1:-nobuild}; shift
if [ "$mode" = build ]; then
  $U -batchmode -nosound -projectPath . -executeMethod NightBuild.EditorTools.NBSceneBuilder.BuildFromCommandLine -nbNoBake -logFile $R/scene.log; grep -E "error CS|NB: scene" $R/scene.log | head -8
  grep -q "NB: scene" $R/scene.log || exit 1
  rm -rf Build_look; $U -batchmode -nosound -projectPath . -executeMethod NightBuild.EditorTools.NBTools.BuildLinux -nbOut Build_look -quit -logFile $R/build_look.log; grep -E "NB: build|error CS" $R/build_look.log | head -3
fi
cfgs=""; for c in "$@"; do cfgs="$cfgs;$PWD/$c"; done; cfgs=${cfgs#;}
[ -z "$cfgs" ] && cfgs="$PWD/Tools/look/A_base.json"
rm -rf $R/looktour; mkdir -p $R/looktour
timeout 1500 ./Build_look/RecursiveImprovement.x86_64 -batchmode -nosound -screen-width 1920 -screen-height 1080 -nbHunt $R/looktour -nbNoIntro -nbZones -nbLookCfg "$cfgs" -logFile $R/looktour.log >/dev/null 2>&1
grep -E "NBLOOK|Exception|NBSCENE" $R/looktour.log | head -120
