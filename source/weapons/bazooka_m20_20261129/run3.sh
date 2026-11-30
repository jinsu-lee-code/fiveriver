# run3.sh 태그 [인수] : 파지 계산 + 1인칭 확대 · 4방향 묶음 + 요약
cd /c/team/source/weapons/bazooka_m20_20261129
"C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b SM_WP_Bazooka_M20_20261129.blend --python grip_pose.py -- --tag $1 ${@:2} 2>&1 | grep "GRIP\|DEBUGTRIG\|Error\|Trace\|line \|PTS" | python -X utf8 -c "
import sys,json
for l in sys.stdin:
    if l.startswith('GRIP'):
        j=json.loads(l[5:])
        for h in ('left','right'): print(h, j[h]['flex'], 'float', j[h]['tip_float_mm'], 'thumb', j[h]['thumb'], 'pen', j[h]['palm_pen_mm'], j[h]['finger_pen_mm'], 'ratio', j[h]['dip_per_pip'])
        print({k:v for k,v in j.items() if k not in ('left','right')})
    elif l.startswith('PTS'): print(l[:900])
    else: print(l)"
cd out; python -c "
from PIL import Image
c=Image.new('RGB',(1100+2*552,1000),'white'); c.paste(Image.open('$1_eyezoom.png').convert('RGB'),(0,0))
for i,x in enumerate(['az270','az225','az090','az000']): c.paste(Image.open('$1_%s.png'%x).convert('RGB').resize((550,464)),(1102+(i%2)*552,(i//2)*500))
c.save('$1_eye.jpg',quality=88)"
