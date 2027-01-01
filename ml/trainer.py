"""Fits models for the API. It keeps no data, holds no secrets and cannot place orders.

Each request holds past rows with labels and later rows without them, so a model can never see the answers it is scored on.
"""
import platform
from typing import Annotated, Literal

import numpy as np
import sklearn
from fastapi import FastAPI, HTTPException
from pydantic import BaseModel, ConfigDict, Field
from sklearn.ensemble import GradientBoostingClassifier
from sklearn.linear_model import LogisticRegression
from sklearn.preprocessing import StandardScaler

SEED = 20270101
VERSIONS = f"python {platform.python_version()}, scikit-learn {sklearn.__version__}, numpy {np.__version__}"
app = FastAPI(title="Ynot trainer", docs_url=None, redoc_url=None)
Row = Annotated[list[float], Field(min_length=1, max_length=50)]


class FitRequest(BaseModel):
    model_config = ConfigDict(extra="forbid", allow_inf_nan=False)
    kind: Literal["Logistic", "BoostedTrees"]
    rows: Annotated[list[Row], Field(min_length=200, max_length=20_000)]
    labels: Annotated[list[bool], Field(min_length=200, max_length=20_000)]
    probe: Annotated[list[Row], Field(min_length=1, max_length=20_000)]


def fit(kind: str, rows, labels, probe):
    """Returns the model as plain numbers, and its probabilities for the probe rows so the caller can check its own copy."""
    x, y = np.asarray(rows, dtype=float), np.asarray(labels, dtype=int)
    if kind == "Logistic":
        scaler = StandardScaler().fit(x)
        m = LogisticRegression(alpha=10.0, max_iter=1000).fit(scaler.transform(x), y)
        model = {"kind": kind, "mean": scaler.mean_.tolist(), "scale": scaler.scale_.tolist(), "coefficients": m.coef_[0].tolist(), "intercept": float(m.intercept_[0]), "trees": []}
        return model, m.predict_proba(scaler.transform(np.asarray(probe, dtype=float)))[:, 1].tolist()
    m = GradientBoostingClassifier(n_estimators=100, learning_rate=0.05, max_depth=2, min_samples_leaf=50, subsample=0.5, random_state=SEED).fit(x, y)
    trees = []
    for stage in m.estimators_[:, 0]:
        t = stage.tree_
        trees.append({"feature": t.feature.tolist(), "threshold": t.threshold.tolist(), "left": t.children_left.tolist(), "right": t.children_right.tolist(),
                      "value": (t.value[:, 0, 0] * m.learning_rate).tolist()})
    prior = y.mean()
    model = {"kind": kind, "mean": [], "scale": [], "coefficients": [], "intercept": float(np.log(prior / (1 - prior))), "trees": trees}
    return model, m.predict_proba(np.asarray(probe, dtype=float))[:, 1].tolist()


@app.get("/health")
def health():
    return {"versions": VERSIONS}


@app.post("/fit")
def post_fit(r: FitRequest):
    width = len(r.rows[0])
    if len(r.rows) != len(r.labels) or any(len(row) != width for row in [*r.rows, *r.probe]):
        raise HTTPException(422, "Rows and labels do not line up.")
    if len(set(r.labels)) < 2:
        raise HTTPException(422, "Both outcomes are needed to train.")
    model, probabilities = fit(r.kind, r.rows, r.labels, r.probe)
    return {"model": model, "probabilities": probabilities, "versions": VERSIONS}
