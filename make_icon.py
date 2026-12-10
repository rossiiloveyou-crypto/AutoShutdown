"""Rebuild app.ico from the checked-in transparent artwork. Requires Pillow."""
from pathlib import Path
from PIL import Image

root = Path(__file__).resolve().parent
with Image.open(root / 'app-icon.png') as image:
    image.convert('RGBA').save(root / 'app.ico', sizes=[(16,16),(20,20),(24,24),(32,32),(40,40),(48,48),(64,64),(128,128),(256,256)])
print('Created app.ico')
