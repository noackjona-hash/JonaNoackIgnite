package main

import (
	"image"
	"math"
)

// Google Light Overlay-Farben
var (
	googleBlue = [3]uint8{26, 115, 232} // Krampfadern (länglich)
	googleRed  = [3]uint8{234, 67, 53}  // Hotspots (rund) & L/R-Warnung
)

// Metrics enthält alle einfachen Kennzahlen für die Oberfläche.
type Metrics struct {
	Width      int     `json:"width"`
	Height     int     `json:"height"`
	Adern      int     `json:"adern"`
	Hotspots   int     `json:"hotspots"`
	AvgL       float64 `json:"avg_l"`
	AvgR       float64 `json:"avg_r"`
	DiffMax    float64 `json:"diff_max"`
	Warn       bool    `json:"warn"`
	Celsius    bool    `json:"celsius"`
	TMin       float64 `json:"t_min"`
	TMax       float64 `json:"t_max"`
	ElapsedMs  float64 `json:"ms"`
	FPS        float64 `json:"fps"`
}

// Params sind die 4 simplen Regler aus der Weboberfläche.
type Params struct {
	Schwelle float64 // Helligkeits-Unterschied zur Haut-Umgebung (Standard: 18)
	Zaun     float64 // Umfang² / (4π·Fläche) ab der es eine Krampfader ist (Standard: 2.5)
	Mitte    float64 // Trennlinie links/rechts 0.25..0.75 (Standard: 0.50)
	Grenze   float64 // Warn-Grenze in °C (Standard: 2.2)
}

// Results bündelt die drei fertigen Bildausgaben + Kennzahlen.
type Results struct {
	Thermal *image.RGBA
	Hotspot *image.RGBA
	Compare *image.RGBA
	OrigMid *image.RGBA
	Metrics Metrics
}

// Analyze führt beide einfachen Analysen in reinem Go aus:
//  1. Adern & Hotspots: Haut maskieren → mit direkter Haut-Umgebung vergleichen → Zaun-Regel
//  2. Rechts-Links: Bild teilen → rechte Seite spiegeln → |Links − Rechts| nur auf Haut prüfen
func Analyze(ti *ThermalImage, p Params) Results {
	w, h := ti.Width, ti.Height
	n := w * h

	// Schritt 1: leicht glätten & Haut vom kühlen Raum trennen (Otsu)
	smooth := boxBlurFloat(grayToFloat(ti.Gray), w, h, 2)
	skin := otsuMask(smooth, w, h)
	skin = morphOpen(skin, w, h, 2)

	// Schritt 2: Durchschnittstemperatur der direkten Haut-Umgebung (kalter Raum zählt nicht!)
	skinF := make([]float32, n)
	prod := make([]float32, n)
	for i := 0; i < n; i++ {
		if skin[i] {
			skinF[i] = 1
			prod[i] = smooth[i]
		}
	}
	rad := maxInt(6, w/14)
	sumBlur := boxBlurFloat(boxBlurFloat(prod, w, h, rad), w, h, rad)
	wgtBlur := boxBlurFloat(boxBlurFloat(skinF, w, h, rad), w, h, rad)

	hotMask := make([]bool, n)
	thr := float32(p.Schwelle)
	for i := 0; i < n; i++ {
		if skin[i] && wgtBlur[i] > 1e-4 {
			if smooth[i]-(sumBlur[i]/wgtBlur[i]) > thr {
				hotMask[i] = true
			}
		}
	}

	// Schritt 3: Zusammenhängende Stellen zählen & mit „Zaun-Regel“ trennen
	minPx := maxInt(25, 50*n/(320*240))
	labels, counts := connectedComponents(hotMask, w, h)
	isVein := make([]bool, len(counts))
	adern, spots := 0, 0

	for id := 1; id < len(counts); id++ {
		if counts[id] < minPx {
			continue
		}
		perim := boundaryLength(labels, w, h, id)
		zaun := (perim * perim) / math.Max(4.0*math.Pi*float64(counts[id]), 1.0)
		if zaun >= p.Zaun {
			isVein[id] = true
			adern++
		} else {
			spots++
		}
	}

	// Ruhiges Graustufen-Overlay: Blau = Ader, Rot = Hotspot
	hotImg := image.NewRGBA(image.Rect(0, 0, w, h))
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			i := y*w + x
			g := float32(ti.Gray[i])
			r, gr, b := g, g, g
			id := labels[i]
			if id > 0 && counts[id] >= minPx {
				col := googleRed
				if isVein[id] {
					col = googleBlue
				}
				if isEdgePixel(labels, w, h, x, y, id) {
					r, gr, b = float32(col[0]), float32(col[1]), float32(col[2])
				} else {
					r = g*0.48 + float32(col[0])*0.52
					gr = g*0.48 + float32(col[1])*0.52
					b = g*0.48 + float32(col[2])*0.52
				}
			}
			putRGB(hotImg, x, y, uint8(r), uint8(gr), uint8(b))
		}
	}

	// Originalbild & Original mit blauer Trennlinie
	thermalImg := image.NewRGBA(image.Rect(0, 0, w, h))
	origMidImg := image.NewRGBA(image.Rect(0, 0, w, h))
	xMid := int(clamp(p.Mitte, 0.25, 0.75) * float64(w))
	lineThick := maxInt(2, w/180)
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			i := y*w + x
			cr, cg, cb := ti.RGB[i*3], ti.RGB[i*3+1], ti.RGB[i*3+2]
			putRGB(thermalImg, x, y, cr, cg, cb)
			if absInt(x-xMid) < lineThick {
				putRGB(origMidImg, x, y, googleBlue[0], googleBlue[1], googleBlue[2])
			} else {
				putRGB(origMidImg, x, y, cr, cg, cb)
			}
		}
	}

	// Schritt 4: Rechts-Links-Vergleich (rechte Seite spiegeln + 3 px vom Rand abziehen)
	halfW := xMid
	if w-xMid < halfW {
		halfW = w - xMid
	}
	overlap := make([]bool, halfW*h)
	var sumL, sumR float64
	var cntL, cntR int
	for y := 0; y < h; y++ {
		for x := 0; x < halfW; x++ {
			lx := xMid - halfW + x
			rx := xMid + halfW - 1 - x
			li := y*w + lx
			ri := y*w + rx
			if skin[li] {
				cntL++
				if ti.Celsius {
					sumL += float64(ti.TempC[li])
				} else {
					sumL += float64(ti.Gray[li])
				}
			}
			if skin[ri] {
				cntR++
				if ti.Celsius {
					sumR += float64(ti.TempC[ri])
				} else {
					sumR += float64(ti.Gray[ri])
				}
			}
			if skin[li] && skin[ri] {
				overlap[y*halfW+x] = true
			}
		}
	}
	overlap = morphErode(overlap, halfW, h, 3)

	limit := p.Grenze
	if !ti.Celsius {
		limit = p.Grenze * 10.0 // einfache Helligkeits-Skala ohne °C-Daten
	}
	warnMask := make([]bool, halfW*h)
	diffMax := 0.0
	warnPx := 0
	for y := 0; y < h; y++ {
		for x := 0; x < halfW; x++ {
			oi := y*halfW + x
			if !overlap[oi] {
				continue
			}
			lx := xMid - halfW + x
			rx := xMid + halfW - 1 - x
			var d float64
			if ti.Celsius {
				d = math.Abs(float64(ti.TempC[y*w+lx] - ti.TempC[y*w+rx]))
			} else {
				d = math.Abs(float64(ti.Gray[y*w+lx]) - float64(ti.Gray[y*w+rx]))
			}
			if d > diffMax {
				diffMax = d
			}
			if d >= limit {
				warnMask[oi] = true
				warnPx++
			}
		}
	}

	compImg := image.NewRGBA(image.Rect(0, 0, halfW, h))
	for y := 0; y < h; y++ {
		for x := 0; x < halfW; x++ {
			lx := xMid - halfW + x
			rx := xMid + halfW - 1 - x
			base := float32(ti.Gray[y*w+lx])*0.65 + float32(ti.Gray[y*w+rx])*0.35
			r, gr, b := base, base, base
			if warnMask[y*halfW+x] {
				if isEdgeBool(warnMask, halfW, h, x, y) {
					r, gr, b = float32(googleRed[0]), float32(googleRed[1]), float32(googleRed[2])
				} else {
					r = base*0.40 + float32(googleRed[0])*0.60
					gr = base*0.40 + float32(googleRed[1])*0.60
					b = base*0.40 + float32(googleRed[2])*0.60
				}
			}
			putRGB(compImg, x, y, uint8(r), uint8(gr), uint8(b))
		}
	}

	var avgL, avgR float64
	if cntL > 0 {
		avgL = sumL / float64(cntL)
	}
	if cntR > 0 {
		avgR = sumR / float64(cntR)
	}

	return Results{
		Thermal: thermalImg,
		Hotspot: hotImg,
		Compare: compImg,
		OrigMid: origMidImg,
		Metrics: Metrics{
			Width:    w,
			Height:   h,
			Adern:    adern,
			Hotspots: spots,
			AvgL:     avgL,
			AvgR:     avgR,
			DiffMax:  diffMax,
			Warn:     warnPx >= 20,
			Celsius:  ti.Celsius,
			TMin:     float64(ti.TMin),
			TMax:     float64(ti.TMax),
		},
	}
}

func grayToFloat(g []uint8) []float32 {
	out := make([]float32, len(g))
	for i, v := range g {
		out[i] = float32(v)
	}
	return out
}

// boxBlurFloat ist ein schneller O(N)-Mittelwertfilter (horizontal + vertikal).
func boxBlurFloat(src []float32, w, h, r int) []float32 {
	tmp := make([]float32, w*h)
	dst := make([]float32, w*h)
	for y := 0; y < h; y++ {
		off := y * w
		var sum float32
		cnt := 0
		for x := 0; x <= r && x < w; x++ {
			sum += src[off+x]
			cnt++
		}
		for x := 0; x < w; x++ {
			tmp[off+x] = sum / float32(cnt)
			if x+r+1 < w {
				sum += src[off+x+r+1]
				cnt++
			}
			if x-r >= 0 {
				sum -= src[off+x-r]
				cnt--
			}
		}
	}
	for x := 0; x < w; x++ {
		var sum float32
		cnt := 0
		for y := 0; y <= r && y < h; y++ {
			sum += tmp[y*w+x]
			cnt++
		}
		for y := 0; y < h; y++ {
			dst[y*w+x] = sum / float32(cnt)
			if y+r+1 < h {
				sum += tmp[(y+r+1)*w+x]
				cnt++
			}
			if y-r >= 0 {
				sum -= tmp[(y-r)*w+x]
				cnt--
			}
		}
	}
	return dst
}

func otsuMask(vals []float32, w, h int) []bool {
	var hist [256]int
	for _, v := range vals {
		iv := int(v + 0.5)
		if iv < 0 {
			iv = 0
		} else if iv > 255 {
			iv = 255
		}
		hist[iv]++
	}
	total := float64(w * h)
	var sumAll float64
	for i := 0; i < 256; i++ {
		sumAll += float64(i * hist[i])
	}
	var sumB, wB, maxVar float64
	thr := 127
	for i := 0; i < 256; i++ {
		wB += float64(hist[i])
		if wB == 0 {
			continue
		}
		wF := total - wB
		if wF == 0 {
			break
		}
		sumB += float64(i * hist[i])
		mB := sumB / wB
		mF := (sumAll - sumB) / wF
		v := wB * wF * (mB - mF) * (mB - mF)
		if v > maxVar {
			maxVar = v
			thr = i
		}
	}
	mask := make([]bool, w*h)
	for i, v := range vals {
		mask[i] = int(v+0.5) > thr
	}
	return mask
}

func morphErode(src []bool, w, h, r int) []bool {
	dst := make([]bool, w*h)
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			ok := true
			for dy := -r; dy <= r && ok; dy++ {
				ny := y + dy
				if ny < 0 || ny >= h {
					ok = false
					break
				}
				for dx := -r; dx <= r; dx++ {
					nx := x + dx
					if nx < 0 || nx >= w || !src[ny*w+nx] {
						ok = false
						break
					}
				}
			}
			dst[y*w+x] = ok
		}
	}
	return dst
}

func morphDilate(src []bool, w, h, r int) []bool {
	dst := make([]bool, w*h)
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			hit := false
			for dy := -r; dy <= r && !hit; dy++ {
				ny := y + dy
				if ny < 0 || ny >= h {
					continue
				}
				for dx := -r; dx <= r; dx++ {
					nx := x + dx
					if nx >= 0 && nx < w && src[ny*w+nx] {
						hit = true
						break
					}
				}
			}
			dst[y*w+x] = hit
		}
	}
	return dst
}

func morphOpen(src []bool, w, h, r int) []bool {
	return morphDilate(morphErode(src, w, h, r), w, h, r)
}

func connectedComponents(mask []bool, w, h int) ([]int, []int) {
	labels := make([]int, w*h)
	counts := []int{0}
	queue := make([]int, 0, 256)
	dirs := [8][2]int{{-1, -1}, {0, -1}, {1, -1}, {-1, 0}, {1, 0}, {-1, 1}, {0, 1}, {1, 1}}
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			start := y*w + x
			if !mask[start] || labels[start] != 0 {
				continue
			}
			id := len(counts)
			cnt := 0
			labels[start] = id
			queue = append(queue[:0], start)
			for head := 0; head < len(queue); head++ {
				cur := queue[head]
				cnt++
				cy, cx := cur/w, cur%w
				for _, d := range dirs {
					nx, ny := cx+d[0], cy+d[1]
					if nx >= 0 && nx < w && ny >= 0 && ny < h {
						ni := ny*w + nx
						if mask[ni] && labels[ni] == 0 {
							labels[ni] = id
							queue = append(queue, ni)
						}
					}
				}
			}
			counts = append(counts, cnt)
		}
	}
	return labels, counts
}

// boundaryLength schätzt den Umfang eines Flecks über die äußeren Kantenpixel.
func boundaryLength(labels []int, w, h, id int) float64 {
	var p float64
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			if labels[y*w+x] != id {
				continue
			}
			n4 := 0
			if x > 0 && labels[y*w+x-1] == id {
				n4++
			}
			if x+1 < w && labels[y*w+x+1] == id {
				n4++
			}
			if y > 0 && labels[(y-1)*w+x] == id {
				n4++
			}
			if y+1 < h && labels[(y+1)*w+x] == id {
				n4++
			}
			if n4 < 4 {
				p += 1.0
			}
		}
	}
	return p
}

func isEdgePixel(labels []int, w, h, x, y, id int) bool {
	return x == 0 || x == w-1 || y == 0 || y == h-1 ||
		labels[y*w+x-1] != id || labels[y*w+x+1] != id ||
		labels[(y-1)*w+x] != id || labels[(y+1)*w+x] != id
}

func isEdgeBool(mask []bool, w, h, x, y int) bool {
	return x == 0 || x == w-1 || y == 0 || y == h-1 ||
		!mask[y*w+x-1] || !mask[y*w+x+1] ||
		!mask[(y-1)*w+x] || !mask[(y+1)*w+x]
}

func putRGB(img *image.RGBA, x, y int, r, g, b uint8) {
	o := img.PixOffset(x, y)
	img.Pix[o] = r
	img.Pix[o+1] = g
	img.Pix[o+2] = b
	img.Pix[o+3] = 255
}

func clamp(v, lo, hi float64) float64 {
	if v < lo {
		return lo
	}
	if v > hi {
		return hi
	}
	return v
}

func absInt(a int) int {
	if a < 0 {
		return -a
	}
	return a
}
