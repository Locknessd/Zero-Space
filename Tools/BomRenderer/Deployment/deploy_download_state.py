"""Read-only transaction resumption decisions. Never guesses ownership after an interrupted activation."""
from pathlib import Path
from deploy_common import DeployError, read_json
from deploy_process import matching


def resume_record(shared, stable, tag):
    record = read_json(Path(shared) / "active-transaction.json", {})
    if not record:
        return None
    if matching(record.get("process")):
        if record.get("version") != tag:
            raise DeployError("DEPLOYMENT_IN_PROGRESS: another version owns the transaction. No publisher was stopped.")
        return record
    state = Path(record.get("state", "missing"))
    if not state.is_file():
        request = read_json(Path(record.get("request", "missing")), {})
        stage = request.get("stage")
        if stage and Path(stable).is_symlink() and Path(stable).resolve() == Path(stage).resolve():
            raise DeployError("INTERRUPTED_ACTIVATION_REVIEW_REQUIRED: previous worker stopped after activation. "
                              "Inspect status and recorded previous release before retrying; no duplicate publisher was started.")
    return None
