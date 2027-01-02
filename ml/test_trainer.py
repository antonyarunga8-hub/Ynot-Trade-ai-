import json
import math
import sys
from pathlib import Path

import numpy as np
import pytest
from fastapi.testclient import TestClient

from trainer import app, fit

client = TestClient(app)
GOLDEN = Path(__file__).parent.parent / "tests" / "Ynot.Domain.Tests" / "golden-models.json"


def data(signal: float, n=3000, width=10, seed=1):
    r = np.random.default_rng(seed)
    x = r.normal(size=(n, width))
    y = r.random(n) < 1 / (1 + np.exp(-signal * x[:, 0]))
    return x.tolist(), y.tolist()


def golden():
    """Small models with their true predictions. The C# tests check that the API computes the same numbers."""
    x, y = data(1.5, 600)
    probe = data(0, 40, seed=2)[0]
    return [{"model": m, "rows": probe, "probabilities": p} for m, p in (fit(k, x, y, probe) for k in ("Logistic", "BoostedTrees"))]


@pytest.mark.parametrize("kind", ["Logistic", "BoostedTrees"])
def test_learns_a_real_signal_and_finds_little_in_noise(kind):
    for signal, low, high in ((1.5, 0.68, 0.85), (0, 0.45, 0.55)):
        x, y = data(signal)
        _, p = fit(kind, x[:2000], y[:2000], x[2000:])
        assert low < np.mean((np.array(p) > 0.5) == np.array(y[2000:])) < high


@pytest.mark.parametrize("kind", ["Logistic", "BoostedTrees"])
def test_same_data_gives_the_same_model(kind):
    x, y = data(1)
    assert fit(kind, x, y, x[:5]) == fit(kind, x, y, x[:5])


def test_golden_file_matches_this_trainer():
    for saved, now in zip(json.loads(GOLDEN.read_text()), golden(), strict=True):
        assert all(math.isclose(a, b, abs_tol=1e-6) for a, b in zip(saved["probabilities"], now["probabilities"], strict=True))


def test_bad_requests_are_refused():
    x, y = data(1, 300)
    ok = {"kind": "Logistic", "rows": x, "labels": y, "probe": x[:2]}
    assert client.post("/fit", json=ok).status_code == 200
    for bad in ({"kind": "pickle"}, {"labels": y[:-1]}, {"labels": [True] * 300}, {"probe": [[1.0]]}, {"rows": x[:10], "labels": y[:10]}, {"testLabels": y}):
        assert client.post("/fit", json=ok | bad).status_code == 422, bad


if __name__ == "__main__" and "--write-golden" in sys.argv:
    GOLDEN.write_text(json.dumps(golden()), encoding="utf8")
