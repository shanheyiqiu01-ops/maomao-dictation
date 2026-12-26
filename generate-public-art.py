import os
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
root=Path(os.environ["USERPROFILE"])/"maomao-dictation-oss-3.1.2"/"源码"
a=Image.open(root/"MaoMaoDictation.png").convert("RGBA")
b=Image.new("RGBA",a.size);b.alpha_composite(a);b.save(root/"MaoMaoDictation.png",optimize=True)
im=Image.new("RGBA",(887,1774),(0,0,0,0)); d=ImageDraw.Draw(im)
dark="#243743"; light="#f5f7f8"; outline="#637989"; white="#ffffff"
d.rounded_rectangle((233,75,654,1745),45,fill="#d8e4e9",outline=outline,width=7)
def circle(x,y,r=67,fill=dark): d.ellipse((x-r,y-r,x+r,y+r),fill=fill,outline=outline,width=4)
def text(x,y,s,size=62):
    f=ImageFont.truetype(r"C:\Windows\Fonts\segoeui.ttf",size)
    d.text((x,y),s,font=f,fill=white,anchor="mm")
circle(335,181,45);d.arc((309,155,361,207),-46,226,fill=white,width=8);d.line((335,150,335,178),fill=white,width=8)
circle(550,181,45);d.rounded_rectangle((537,153,563,192),12,fill=white);d.arc((529,161,571,206),0,180,fill=white,width=5);d.line((550,205,550,219),fill=white,width=5)
circle(443,434,172);circle(443,434,86,fill="#405969")
for x,y,pts in [(443,305,[(0,-16),(-15,9),(15,9)]),(443,565,[(0,16),(-15,-9),(15,-9)]),(311,434,[(-16,0),(9,-15),(9,15)]),(574,434,[(16,0),(-9,-15),(-9,15)])]:
    d.polygon([(x+a,y+b) for a,b in pts],fill=white)
for x,y,s in [(355,686,"<"),(355,840,"⌂"),(355,992,"≡"),(529,686,"+"),(529,840,"−"),(529,992,"TV")]:
    circle(x,y,65);text(x,y,s,48 if s=="TV" else 62)
im.save(root/"rc003.png",optimize=True)

