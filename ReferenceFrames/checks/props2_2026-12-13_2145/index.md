# Props re-check 2

Build: claude/project-thread-b64ku9 c74b439 + claude/nii-hunt (local merge bf44713, includes the poster flush fix). Scene + Linux build: errors=0.
Audit at hunt_start: float=61 sunk=13 zfight=0 doorblock=0 ontop=1 textmesh=1

Fixed compared with props_2121:
- The CRT screens face the guard chair (cctv_guardchair, secpost_monitors).
- The cable nest is visible in the server hall (cable_nest).
- Fire cabinets are out of the wall.
- No zfight and no doorblock.
- The win55 posters sit flush (win51, win55_poster).

Still open, facility thread:
- old_military_crate: floats 13.6 cm on every rack, Rack_1-6 (61 FLOAT lines, all this one model). Its pivot or bounds look offset. Snap it by its renderer bounds.
- SovietWindow WindowHardware: 19.5 cm into the cut wall segments (6 windows).
- CRTBezel: 3.3 cm into the SecurityPost east wall (monitors 4-6), so the shelf sits slightly too close.

Still open, mine (nii-hunt):
- UNIT7_SpareArm: 13.6 cm into Wall_South, plus ONTOP on a workbench drawer.
- SpareHead: 3.4 cm into the floor.
- EmergencyLamp: 3 cm into the AH_W lintel.
- CCTVHousing_2: 1.6 cm.
- FuseBox "ASOSIY" is still a TextMesh label.
