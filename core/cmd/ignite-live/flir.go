package main

import (
	"bytes"
	"encoding/binary"
	"image"
	"image/color"
	_ "image/jpeg"
	"image/png"
	"math"
	"os"
	"sort"
)

// ThermalImage enthält das Graustufenbild, die Inferno-Vorschau und (bei FLIR-Dateien) echte °C-Werte.
type ThermalImage struct {
	Width   int
	Height  int
	Gray    []uint8
	RGB     []uint8 // 3 Bytes pro Pixel (R, G, B)
	TempC   []float32
	TMin    float32
	TMax    float32
	Celsius bool
}

// LoadThermalFile liest eine Bilddatei von der Festplatte.
func LoadThermalFile(path string) (*ThermalImage, error) {
	data, err := os.ReadFile(path)
	if err != nil {
		return nil, err
	}
	return DecodeThermalBytes(data, 0)
}

// DecodeThermalBytes dekodiert zuerst 16-Bit-FLIR-FFF-Daten, sonst normales JPEG/PNG.
func DecodeThermalBytes(data []byte, maxWidth int) (*ThermalImage, error) {
	if ti, ok := parseFLIRFFF(data); ok {
		if maxWidth > 0 && ti.Width > maxWidth {
			return resizeThermal(ti, maxWidth), nil
		}
		return ti, nil
	}

	img, _, err := image.Decode(bytes.NewReader(data))
	if err != nil {
		return nil, err
	}
	b := img.Bounds()
	w, h := b.Dx(), b.Dy()
	ti := &ThermalImage{
		Width:  w,
		Height: h,
		Gray:   make([]uint8, w*h),
		RGB:    make([]uint8, w*h*3),
	}
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			c := color.RGBAModel.Convert(img.At(b.Min.X+x, b.Min.Y+y)).(color.RGBA)
			i := y*w + x
			ti.RGB[i*3] = c.R
			ti.RGB[i*3+1] = c.G
			ti.RGB[i*3+2] = c.B
			g := 0.299*float64(c.R) + 0.587*float64(c.G) + 0.114*float64(c.B)
			if g > 255 {
				g = 255
			}
			ti.Gray[i] = uint8(g + 0.5)
		}
	}
	if maxWidth > 0 && ti.Width > maxWidth {
		return resizeThermal(ti, maxWidth), nil
	}
	return ti, nil
}

// parseFLIRFFF liest eingebettete 16-Bit-Rohdaten & Planck-Konstanten aus einem FLIR-JPEG.
func parseFLIRFFF(data []byte) (*ThermalImage, bool) {
	if len(data) < 4 || data[0] != 0xFF || data[1] != 0xD8 {
		return nil, false
	}
	chunks := map[byte][]byte{}
	pos := 2
	for pos < len(data)-4 && data[pos] == 0xFF {
		marker := data[pos+1]
		if marker == 0xDA {
			break
		}
		slen := int(binary.BigEndian.Uint16(data[pos+2 : pos+4]))
		if slen < 2 || pos+2+slen > len(data) {
			break
		}
		seg := data[pos+4 : pos+2+slen]
		if marker == 0xE1 && len(seg) >= 8 && string(seg[:5]) == "FLIR\x00" {
			chunks[seg[6]] = seg[8:]
		}
		pos += 2 + slen
	}
	if len(chunks) == 0 {
		return nil, false
	}

	keys := make([]int, 0, len(chunks))
	for k := range chunks {
		keys = append(keys, int(k))
	}
	sort.Ints(keys)
	var fff []byte
	for _, k := range keys {
		fff = append(fff, chunks[byte(k)]...)
	}
	if len(fff) < 32 {
		return nil, false
	}
	idxOff := int(binary.BigEndian.Uint32(fff[24:28]))
	idxCnt := int(binary.BigEndian.Uint32(fff[28:32]))

	var rawOff, rawLen, camOff, camLen int
	hasRaw, hasCam := false, false
	for i := 0; i < idxCnt; i++ {
		s := idxOff + i*32
		if s+20 > len(fff) {
			break
		}
		rtype := binary.BigEndian.Uint16(fff[s : s+2])
		roff := int(binary.BigEndian.Uint32(fff[s+12 : s+16]))
		rlen := int(binary.BigEndian.Uint32(fff[s+16 : s+20]))
		if rtype == 1 {
			rawOff, rawLen, hasRaw = roff, rlen, true
		} else if rtype == 0x20 {
			camOff, camLen, hasCam = roff, rlen, true
		}
	}
	if !hasRaw || !hasCam || camOff+784 > len(fff) || rawOff+32 > len(fff) || rawOff+rawLen > len(fff) || camOff+camLen > len(fff) {
		return nil, false
	}

	ci := fff[camOff : camOff+camLen]
	var bo binary.ByteOrder = binary.BigEndian
	if binary.LittleEndian.Uint16(ci[0:2]) == 2 {
		bo = binary.LittleEndian
	}
	f32 := func(off int) float64 { return float64(math.Float32frombits(bo.Uint32(ci[off : off+4]))) }
	emis := f32(32)
	if emis < 0.1 {
		emis = 0.1
	}
	reflK := f32(40)
	r1 := f32(88)
	bConst := f32(92)
	fConst := f32(96)
	oConst := float64(int32(bo.Uint32(ci[776:780])))
	r2 := f32(780)
	if r2 == 0 || r1 == 0 || reflK <= 0 {
		return nil, false
	}

	rhdr := fff[rawOff : rawOff+32]
	var rbo binary.ByteOrder = binary.BigEndian
	if binary.LittleEndian.Uint16(rhdr[0:2]) == 2 {
		rbo = binary.LittleEndian
	}
	w := int(rbo.Uint16(rhdr[2:4]))
	h := int(rbo.Uint16(rhdr[4:6]))
	if w <= 0 || h <= 0 || w > 4096 || h > 4096 {
		return nil, false
	}
	payload := fff[rawOff+32 : rawOff+rawLen]
	rawRefl := r1/(r2*(math.Exp(bConst/reflK)-fConst)) - oConst

	toCelsius := func(raw uint16) float32 {
		rawObj := (float64(raw) - (1.0-emis)*rawRefl) / emis
		val := r1/(r2*(rawObj+oConst)) + fConst
		if val < 1.0001 {
			val = 1.0001
		}
		return float32(bConst/math.Log(val) - 273.15)
	}

	vals := make([]uint16, w*h)
	if len(payload) >= 4 && string(payload[:4]) == "\x89PNG" {
		pngImg, err := png.Decode(bytes.NewReader(payload))
		if err != nil {
			return nil, false
		}
		pb := pngImg.Bounds()
		if pb.Dx() != w || pb.Dy() != h {
			w, h = pb.Dx(), pb.Dy()
			vals = make([]uint16, w*h)
		}
		for y := 0; y < h; y++ {
			for x := 0; x < w; x++ {
				g16 := color.Gray16Model.Convert(pngImg.At(pb.Min.X+x, pb.Min.Y+y)).(color.Gray16)
				vals[y*w+x] = g16.Y
			}
		}
		// Bei FLIR-PNG ist die Byte-Reihenfolge je nach Kameramodell gedreht
		sample := make([]float32, 0, 256)
		step := maxInt(1, len(vals)/200)
		for i := 0; i < len(vals); i += step {
			sw := (vals[i] >> 8) | (vals[i] << 8)
			sample = append(sample, toCelsius(sw))
		}
		sort.Slice(sample, func(i, j int) bool { return sample[i] < sample[j] })
		med := sample[len(sample)/2]
		if med > -10 && med < 60 {
			for i := range vals {
				vals[i] = (vals[i] >> 8) | (vals[i] << 8)
			}
		}
	} else {
		if len(payload) < w*h*2 {
			return nil, false
		}
		for i := 0; i < w*h; i++ {
			vals[i] = rbo.Uint16(payload[i*2 : i*2+2])
		}
	}

	tempC := make([]float32, w*h)
	sorted := make([]float32, w*h)
	for i, v := range vals {
		tc := toCelsius(v)
		tempC[i] = tc
		sorted[i] = tc
	}
	sort.Slice(sorted, func(i, j int) bool { return sorted[i] < sorted[j] })
	tMin := sorted[int(float64(len(sorted)-1)*0.02)]
	tMax := sorted[int(float64(len(sorted)-1)*0.995)]
	if tMax-tMin < 1.0 {
		tMax = tMin + 1.0
	}

	gray := make([]uint8, w*h)
	rgb := make([]uint8, w*h*3)
	for i, tc := range tempC {
		n := (tc - tMin) / (tMax - tMin) * 255.0
		if n < 0 {
			n = 0
		} else if n > 255 {
			n = 255
		}
		g := uint8(n)
		gray[i] = g
		c := infernoLUT[g]
		rgb[i*3], rgb[i*3+1], rgb[i*3+2] = c[0], c[1], c[2]
	}

	return &ThermalImage{
		Width:   w,
		Height:  h,
		Gray:    gray,
		RGB:     rgb,
		TempC:   tempC,
		TMin:    tMin,
		TMax:    tMax,
		Celsius: true,
	}, true
}

func resizeThermal(src *ThermalImage, targetW int) *ThermalImage {
	targetH := maxInt(1, src.Height*targetW/src.Width)
	dst := &ThermalImage{
		Width:   targetW,
		Height:  targetH,
		Gray:    make([]uint8, targetW*targetH),
		RGB:     make([]uint8, targetW*targetH*3),
		TMin:    src.TMin,
		TMax:    src.TMax,
		Celsius: src.Celsius,
	}
	if src.Celsius {
		dst.TempC = make([]float32, targetW*targetH)
	}
	for y := 0; y < targetH; y++ {
		sy := y * src.Height / targetH
		for x := 0; x < targetW; x++ {
			sx := x * src.Width / targetW
			si := sy*src.Width + sx
			di := y*targetW + x
			dst.Gray[di] = src.Gray[si]
			dst.RGB[di*3] = src.RGB[si*3]
			dst.RGB[di*3+1] = src.RGB[si*3+1]
			dst.RGB[di*3+2] = src.RGB[si*3+2]
			if src.Celsius {
				dst.TempC[di] = src.TempC[si]
			}
		}
	}
	return dst
}

// Kompakte Inferno-Farbtabelle (8 Stützpunkte, linear interpoliert).
var infernoLUT = func() [256][3]uint8 {
	stops := [][4]float64{
		{0.00, 0, 0, 4},
		{0.16, 40, 11, 84},
		{0.33, 101, 21, 110},
		{0.50, 159, 42, 99},
		{0.66, 212, 72, 66},
		{0.82, 245, 125, 21},
		{0.93, 250, 193, 39},
		{1.00, 252, 255, 164},
	}
	var lut [256][3]uint8
	for i := 0; i < 256; i++ {
		t := float64(i) / 255.0
		for j := 0; j < len(stops)-1; j++ {
			a, b := stops[j], stops[j+1]
			if t >= a[0] && t <= b[0] {
				f := (t - a[0]) / (b[0] - a[0])
				lut[i] = [3]uint8{
					uint8(a[1] + (b[1]-a[1])*f),
					uint8(a[2] + (b[2]-a[2])*f),
					uint8(a[3] + (b[3]-a[3])*f),
				}
				break
			}
		}
	}
	return lut
}()

func maxInt(a, b int) int {
	if a > b {
		return a
	}
	return b
}
