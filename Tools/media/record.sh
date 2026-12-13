#!/bin/bash
# Build the scene + Linux player and record offscreen (no window on screen). Usage: Tools/media/record.sh [clip|tz4|both|build]
cd /home/salokhiddin/Документы/RecursiveImprovement; R=$PWD/Recordings; U=/home/salokhiddin/Unity/Hub/Editor/6000.3.25f1/Editor/Unity
export __NV_PRIME_RENDER_OFFLOAD=1 __GLX_VENDOR_LIBRARY_NAME=nvidia
export PULSE_SERVER=none SDL_AUDIODRIVER=dummy AUDIODEV=null ALSA_CONFIG_PATH=/home/salokhiddin/Документы/RecursiveImprovement/Tools/media/asound_null.conf   # tests never make a sound on the laptop
mode=${1:-clip}
if [ "$mode" != "norebuild" ] && [ "$mode" != "looknb" ] && [ "$mode" != "storynb" ] && [ "$mode" != "huntnb" ]; then
  $U -batchmode -nosound -projectPath . -executeMethod NightBuild.EditorTools.NBSceneBuilder.BuildFromCommandLine -nbNoBake -logFile $R/scene.log; grep -E "error CS|NB: scene" $R/scene.log | head -8
  grep -q "NB: scene" $R/scene.log || exit 1
  rm -rf Build_new; $U -batchmode -nosound -projectPath . -executeMethod NightBuild.EditorTools.NBTools.BuildLinux -nbOut Build_new -quit -logFile $R/build.log; grep -E "NB: build|error CS" $R/build.log | head -3
fi
if [ "$mode" = clip ] || [ "$mode" = both ] || [ "$mode" = norebuild ]; then
  rm -rf $R/clip; timeout 2400 ./Build_new/RecursiveImprovement.x86_64 -batchmode -nosound -nbClip $R/clip -logFile $R/clip.log >/dev/null 2>&1; grep -E "NBSHOT|NBTEASER|Exception" $R/clip.log | head -20
fi
if [ "$mode" = tz4 ] || [ "$mode" = both ]; then
  rm -rf $R/tz4; timeout 2400 ./Build_new/RecursiveImprovement.x86_64 -batchmode -nosound -nbTeaser2 $R/tz4 -logFile $R/tz4.log >/dev/null 2>&1; grep -E "NBSHOT|NBTEASER|Exception" $R/tz4.log | head -30
fi
if [ "$mode" = look ] || [ "$mode" = looknb ]; then
  rm -rf $R/look; timeout 1800 ./Build_new/RecursiveImprovement.x86_64 -batchmode -nosound -nbLook $R/look -logFile $R/look.log >/dev/null 2>&1; grep -E "NBLOOK|Exception" $R/look.log | head -20
fi
if [ "$mode" = all ]; then
  rm -rf $R/clip $R/look; timeout 2400 ./Build_new/RecursiveImprovement.x86_64 -batchmode -nosound -nbClip $R/clip -logFile $R/clip.log >/dev/null 2>&1; grep -E "NBSHOT|Exception" $R/clip.log | head -5
  timeout 1800 ./Build_new/RecursiveImprovement.x86_64 -batchmode -nosound -nbLook $R/look -logFile $R/look.log >/dev/null 2>&1; grep -E "NBLOOK: done|Exception" $R/look.log | head -5
  timeout 2400 ./Build_new/RecursiveImprovement.x86_64 -batchmode -nosound -nbPlay x -logFile $R/play10.log >/dev/null 2>&1; grep -E "NBPLAY|NBVLINE|Exception" $R/play10.log | head -60
fi
if [ "$mode" = story ] || [ "$mode" = storynb ]; then
  rm -rf $R/story $R/storylate
  timeout 3000 ./Build_new/RecursiveImprovement.x86_64 -batchmode -nosound -nbStory $R/story -logFile $R/story.log >/dev/null 2>&1; grep -E "NBSTORY|Exception" $R/story.log | head -8
  timeout 3000 ./Build_new/RecursiveImprovement.x86_64 -batchmode -nosound -nbStoryLate $R/storylate -logFile $R/storylate.log >/dev/null 2>&1; grep -E "NBSTORY|Exception" $R/storylate.log | head -8
fi
if [ "$mode" = hunt ] || [ "$mode" = huntnb ]; then
  rm -rf $R/hunt
  timeout 900 ./Build_new/RecursiveImprovement.x86_64 -batchmode -nosound -nosound -nbHunt $R/hunt -logFile $R/hunt.log >/dev/null 2>&1; grep -E "NBHT|NBHUNT|NBSTING|Exception" $R/hunt.log | head -60
fi
