package segmentation

import (
	"testing"

	"ignite-core/pkg/imageutil"
)

func TestCalculateOtsuAndMultiOtsuThresholds(t *testing.T) {
	empty := imageutil.NewGrayMatrix(0, 0)
	if got := CalculateOtsuThreshold(empty); got != 128 {
		t.Fatalf("expected fallback 128 on empty image, got %d", got)
	}
	tLowE, tHighE, _, _ := CalculateMultiOtsuThresholds(empty)
	if tLowE != 85 || tHighE != 160 {
		t.Fatalf("expected fallback (85, 160) on empty image, got (%d, %d)", tLowE, tHighE)
	}

	// Trimodal synthetic distribution: background (15), cool distal toes (95), warm plantar core (185)
	img := imageutil.NewGrayMatrix(60, 40)
	for y := 0; y < 40; y++ {
		for x := 0; x < 60; x++ {
			switch {
			case x < 20:
				img.Set(x, y, 15)
			case x < 40:
				img.Set(x, y, 95)
			default:
				img.Set(x, y, 185)
			}
		}
	}

	otsu := CalculateOtsuThreshold(img)
	if otsu < 15 || otsu >= 185 {
		t.Fatalf("unexpected Otsu threshold %d outside [15, 185)", otsu)
	}

	tLow, tHigh, _, _ := CalculateMultiOtsuThresholds(img)
	if !(tLow >= 15 && tLow < 95 && tHigh >= 95 && tHigh < 185 && tLow < tHigh) {
		t.Fatalf("unexpected Multi-Otsu thresholds tLow=%d tHigh=%d for modes 15/95/185", tLow, tHigh)
	}
}

func TestChamferDistanceTransform(t *testing.T) {
	mask := imageutil.NewGrayMatrix(9, 9)
	for y := 1; y <= 7; y++ {
		for x := 1; x <= 7; x++ {
			mask.Set(x, y, 255)
		}
	}

	dist := ChamferDistanceTransform(mask)
	center := dist.Data[4*9+4]
	edge := dist.Data[1*9+4]
	bg := dist.Data[0]

	if bg != 0 {
		t.Fatalf("expected background distance 0, got %f", bg)
	}
	if !(edge > 0 && edge <= 1.5) {
		t.Fatalf("expected edge distance near 1.0, got %f", edge)
	}
	if !(center >= 3.5 && center <= 4.5) {
		t.Fatalf("expected 7x7 square center distance near 4.0, got %f", center)
	}
}
