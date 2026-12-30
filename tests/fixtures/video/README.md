# Video

`half-white-3s.mp4` is made up, with no game content: 3 s at 30 fps, 320 x 180, H.264, dark grey on the left half and white on the right. It checks that Windows' decoder is used correctly (`VideoFileTests`). Made with:

```
ffmpeg -f lavfi -i "color=0x404040:s=320x180:r=30:d=3" -vf "drawbox=x=160:y=0:w=160:h=180:color=white:t=fill" -c:v libx264 -preset veryslow -g 30 -pix_fmt yuv420p -map_metadata -1 half-white-3s.mp4
```
