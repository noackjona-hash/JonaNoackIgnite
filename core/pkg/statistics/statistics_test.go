package statistics

import (
	"testing"

	"ignite-core/pkg/imageutil"
)

func TestCalculateMADThresholdEmptyAndBimodalRobustness(t *testing.T) {
	diff := imageutil.NewGrayMatrix(10, 10)
	orig := imageutil.NewGrayMatrix(10, 10)
	zeroMask := imageutil.NewGrayMatrix(10, 10)

	emptyStats := CalculateMADThreshold(diff, orig, zeroMask, 3.0)
	if emptyStats.Threshold != 255 {
		t.Fatalf("expected threshold 255 on empty mask, got %d", emptyStats.Threshold)
	}

	// Build 100x100 tissue region where top-hat residuals hover around 10..12
	// while a cold toe zone coexists with warm forefoot tissue (orig bimodal 80 vs 170).
	w, h := 100, 100
	diff = imageutil.NewGrayMatrix(w, h)
	orig = imageutil.NewGrayMatrix(w, h)
	mask := imageutil.NewGrayMatrix(w, h)
	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			mask.Set(x, y, 255)
			diff.Set(x, y, uint8(10+(x+y)%3)) // tight residual 10..12
			if x < 50 {
				orig.Set(x, y, 80) // cold toes
			} else {
				orig.Set(x, y, 170) // warm forefoot
			}
		}
	}
	// Plant small focal inflammatory spot
	for y := 40; y < 46; y++ {
		for x := 70; x < 76; x++ {
			diff.Set(x, y, 65)
			orig.Set(x, y, 235)
		}
	}

	stats := CalculateMADThreshold(diff, orig, mask, 3.0)
	if stats.Median < 9 || stats.Median > 13 {
		t.Fatalf("expected O(N) median near 11, got %.2f", stats.Median)
	}
	if stats.Threshold >= 65 || stats.Threshold <= 12 {
		t.Fatalf("expected threshold between background (12) and focal peak (65), got %d", stats.Threshold)
	}
}

func TestExtractHotspotsConfirmedCluster(t *testing.T) {
	w, h := 120, 120
	bin := imageutil.NewGrayMatrix(w, h)
	orig := imageutil.NewGrayMatrix(w, h)
	body := imageutil.NewGrayMatrix(w, h)
	dist := imageutil.NewFloatMatrix(w, h)

	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			body.Set(x, y, 255)
			orig.Set(x, y, 140)
			dist.Data[y*w+x] = 20.0
		}
	}

	// Circular lesion in the upper anatomical half (y=25..41, x=50..66)
	for y := 25; y <= 41; y++ {
		for x := 50; x <= 66; x++ {
			dx, dy := x-58, y-33
			if dx*dx+dy*dy <= 49 {
				bin.Set(x, y, 255)
				orig.Set(x, y, 225)
			}
		}
	}

	opts := DefaultFilterOptions()
	opts.OrigMedian = 140.0
	opts.BodyMask = body

	regions, filtered := ExtractHotspots(bin, orig, dist, w*h, opts)
	if len(regions) == 0 {
		t.Fatalf("expected at least 1 hotspot candidate")
	}

	var confirmed int
	for _, r := range regions {
		if r.Status == "CONFIRMED_HOTSPOT" {
			confirmed++
			if r.AreaPixels < 100 || r.Circularity <= 0.3 {
				t.Fatalf("unexpected confirmed cluster geometry: area=%d circ=%.3f", r.AreaPixels, r.Circularity)
			}
		}
	}
	if confirmed != 1 {
		t.Fatalf("expected exactly 1 CONFIRMED_HOTSPOT, got %d (regions=%+v)", confirmed, regions)
	}
	if filtered.At(58, 33) != 255 {
		t.Fatalf("expected center pixel (58,33) retained in filtered mask")
	}
}
