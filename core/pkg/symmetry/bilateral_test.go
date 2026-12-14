package symmetry

import (
	"testing"

	"ignite-core/pkg/imageutil"
)

func TestMirrorHorizontalInvolution(t *testing.T) {
	src := imageutil.NewGrayMatrix(5, 3)
	src.Set(0, 1, 42)
	src.Set(4, 1, 99)

	mirrored := MirrorHorizontal(src)
	if mirrored.At(4, 1) != 42 || mirrored.At(0, 1) != 99 {
		t.Fatalf("unexpected mirrored pixels: (4,1)=%d (0,1)=%d", mirrored.At(4, 1), mirrored.At(0, 1))
	}

	doubleMirrored := MirrorHorizontal(mirrored)
	if doubleMirrored.At(0, 1) != 42 || doubleMirrored.At(4, 1) != 99 {
		t.Fatalf("double mirror did not restore original pixels")
	}
}

func TestAnalyzeBilateralSymmetrySymmetricVsPathologic(t *testing.T) {
	w, h := 60, 100
	left := imageutil.NewGrayMatrix(w, h)
	right := imageutil.NewGrayMatrix(w, h)
	mask := imageutil.NewGrayMatrix(w, h)

	for y := 0; y < h; y++ {
		for x := 0; x < w; x++ {
			left.Set(x, y, 130)
			right.Set(x, y, 130)
			mask.Set(x, y, 255)
		}
	}

	symRes := AnalyzeBilateralSymmetry(left, right, mask, mask, 20.0)
	if symRes.OverallStatus != "SYMMETRIC_BENIGN" || symRes.MaxDeltaT != 0 {
		t.Fatalf("expected SYMMETRIC_BENIGN with 0 delta, got status=%s max=%.2f", symRes.OverallStatus, symRes.MaxDeltaT)
	}
	if len(symRes.Zones) != 4 {
		t.Fatalf("expected 4 anatomical zones, got %d", len(symRes.Zones))
	}

	// Simulate unilateral Hallux hotspot on the left foot (top zone y=10..39)
	for y := 15; y < 35; y++ {
		for x := 10; x < 50; x++ {
			left.Set(x, y, 190) // +60 LSB delta
		}
	}

	asymRes := AnalyzeBilateralSymmetry(left, right, mask, mask, 20.0)
	if asymRes.OverallStatus != "PATHOLOGICAL_ASYMMETRY" {
		t.Fatalf("expected PATHOLOGICAL_ASYMMETRY, got %s (max=%.2f)", asymRes.OverallStatus, asymRes.MaxDeltaT)
	}
	if !asymRes.Zones[0].IsPathologic || asymRes.Zones[0].Status != "CRITICAL_INFLAMMATION" {
		t.Fatalf("expected hallux zone flagged CRITICAL_INFLAMMATION, got %+v", asymRes.Zones[0])
	}
}
