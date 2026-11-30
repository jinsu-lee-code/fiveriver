# 확인용 렌더 10장을 한 장으로 묶는다: python sheet.py 태그
import sys
from PIL import Image
t=sys.argv[1]; n=['az000','az045','az090','az135','az180','az225','az270','az315','under','eye']
c=Image.new('RGB',(5*452,2*382),'white')
for i,x in enumerate(n):
    try: c.paste(Image.open('out/%s_%s.png'%(t,x)).convert('RGB').resize((450,380)),((i%5)*452,(i//5)*382))
    except Exception as e: print(e)
c.save('out/%s_sheet.jpg'%t,quality=88)
