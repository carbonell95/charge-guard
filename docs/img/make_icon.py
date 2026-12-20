from PIL import Image, ImageDraw
import sys
S=1024
G=(57,255,20,255)      # neon green
K=(28,28,28,255)       # matte black
D=(18,40,18,255)       # dark green for fill
def render(level_fill=True):
    im=Image.new("RGBA",(S,S),(0,0,0,0))
    d=ImageDraw.Draw(im)
    # black rounded square background
    d.rounded_rectangle([24,24,S-24,S-24],radius=190,fill=K)
    # battery body (vertical)
    bx0,by0,bx1,by1=262,250,762,930
    d.rounded_rectangle([bx0,by0,bx1,by1],radius=80,outline=G,width=44)
    # terminal
    d.rounded_rectangle([422,170,602,262],radius=30,fill=G)
    # charge fill (bottom 45%) subtle
    d.rounded_rectangle([bx0+70,815,bx1-70,by1-70],radius=30,fill=(57,255,20,110))
    # glasses: two round lenses + bridge
    for cx in (402,622):
        d.ellipse([cx-92,430,cx+92,614],outline=G,width=30)
        d.ellipse([cx-30,492,cx+30,552],fill=G)   # pupils
    d.line([494,505,530,505],fill=G,width=26)
    d.line([310,500,262,470],fill=G,width=24)  # temples
    d.line([714,500,762,470],fill=G,width=24)
    # eyebrows (raised = clever)
    d.arc([322,360,482,440],start=200,end=330,fill=G,width=22)
    d.arc([542,360,702,440],start=210,end=340,fill=G,width=22)
    # smile
    d.arc([382,600,642,800],start=20,end=160,fill=G,width=34)
    # lightning bolt on chest-ish? keep it clean: small bolt bottom
    return im
big=render()
big.save("/tmp/icon/icon_1024.png")
sizes=[256,128,64,48,32,24,16]
imgs=[big.resize((s,s),Image.LANCZOS) for s in sizes]
imgs[0].save(sys.argv[1],format="ICO",sizes=[(s,s) for s in sizes],append_images=imgs[1:])
big.resize((256,256),Image.LANCZOS).save("/tmp/icon/icon_256.png")
big.resize((32,32),Image.LANCZOS).resize((128,128),Image.NEAREST).save("/tmp/icon/icon_32_zoom.png")
