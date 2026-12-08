"""Replant Swap Workshop thumbnail. Usage: python replant_swap.py OUT.jpg"""
import sys
from tbstyle import *

img = canvas()
frame(img)
shadow_text(img, (92, 70), "Replant Swap", font("georgiab.ttf", 120))
shadow_text(img, (98, 222), "Mark the next tree or crop. It's planted after the harvest.", font("Candarab.ttf", 44), MINT, 3)

ground(img, 110, 1490, 690)
for x, h in ((390, 330), (230, 290), (560, 300)):
    pine(img, x, 692, h)
arrow(img, 720, 540, 980)
oak(img, 1250, 692, 360)

lab = font("Candarab.ttf", 40)
plaque(img, (280, 300, 500, 362), "now: pine", lab, dark=True)
plaque(img, (1130, 300, 1370, 362), "next: oak", lab)
finish(img, sys.argv[1])
