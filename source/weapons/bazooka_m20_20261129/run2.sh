# run2.sh 태그 [인수] : 파지 계산 + 6방향 묶음
cd /c/team/source/weapons/bazooka_m20_20261129
"C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b SM_WP_Bazooka_M20_20261129.blend --python grip_pose.py -- --tag $1 ${@:2} 2>&1 | grep "GRIP\|DEBUGTRIG\|Error\|Trace\|line " | cut -c1-2300
cd out; python -c "
from PIL import Image
n=['az225','az270','az090','az045','az000','under']
c=Image.new('RGB',(3*752,2*636),'white')
for i,x in enumerate(n): c.paste(Image.open('$1_%s.png'%x).convert('RGB').resize((750,634)),((i%3)*752,(i//3)*636))
c.save('$1_big.jpg',quality=88)"
