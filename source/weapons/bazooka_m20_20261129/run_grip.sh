# run_grip.sh 태그 [추가 인수] : 파지 자세 계산 + 렌더 + 묶음
cd /c/team/source/weapons/bazooka_m20_20261129
"C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b SM_WP_Bazooka_M20_20261129.blend --python grip_pose.py -- --tag $1 ${@:2} 2>&1 | grep -i "PALM\|GRIP\|error\|Traceback\|line " | tail
python sheet.py $1; cd out; python -c "
from PIL import Image
n=['az225','az270','az090','under']
c=Image.new('RGB',(2*902,2*762),'white')
for i,x in enumerate(n): c.paste(Image.open('$1_%s.png'%x).convert('RGB'),((i%2)*902,(i//2)*762))
c.save('$1_big.jpg',quality=88)"
