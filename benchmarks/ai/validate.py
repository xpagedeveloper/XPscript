"""Offline validation of AI benchmark datasets and recorded results."""
import argparse
import json
from pathlib import Path

from jsonschema import Draft202012Validator
from referencing import Registry, Resource

ROOT = Path(__file__).resolve().parents[2]


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def validator(name):
    schemas = ROOT / "schemas"
    registry = Registry()
    for filename in ("compiler-result.schema.json", "compiler-diagnostic.schema.json"):
        schema = load(schemas / filename)
        resource = Resource.from_contents(schema)
        registry = registry.with_resource(filename, resource)
        if "$id" in schema:
            registry = registry.with_resource(schema["$id"], resource)
    schema = load(schemas / name)
    Draft202012Validator.check_schema(schema)
    return Draft202012Validator(schema, registry=registry)


def validate_dataset(dataset):
    validator("ai-benchmark.schema.json").validate(dataset)
    tasks = {task["id"]: task for task in dataset["tasks"]}
    if len(tasks) != len(dataset["tasks"]):
        raise ValueError("Duplicate task ID")
    return tasks


def normalize(text):
    return text.replace("\r\n", "\n")


def validate_result(dataset, record):
    tasks = validate_dataset(dataset)
    validator("ai-benchmark-result.schema.json").validate(record)
    if record["datasetVersion"] != dataset["datasetVersion"]:
        raise ValueError("Dataset version mismatch")
    if record["taskId"] not in tasks:
        raise ValueError("Unknown task ID")
    task = tasks[record["taskId"]]
    for attempt in record["attempts"]:
        results = attempt["compilerResults"]
        if results[0]["operation"] != "validate":
            raise ValueError("Attempt must begin with validation")
        if len(results) > 2:
            raise ValueError("Expected validation and optional compilation")
        for result in results:
            if result["compilerVersion"] != record["compilerVersion"]:
                raise ValueError("Compiler version mismatch")
        if len(results) == 2 and (
            results[0]["result"] != "ok" or results[1]["operation"] != "compile"
        ):
            raise ValueError("Compilation requires successful validation")
    behavior = record["behavior"]
    if behavior["status"] == "not-run":
        if "actualStdout" in behavior or "exitCode" in behavior:
            raise ValueError("Not-run must not contain execution observations")
        return
    final = record["attempts"][-1]["compilerResults"][-1]
    if final["operation"] != "compile" or final["result"] != "ok":
        raise ValueError("Behavior requires successful compilation")
    if "actualStdout" not in behavior or "exitCode" not in behavior:
        raise ValueError("Behavior requires stdout and exit code")
    expected = task["behavior"]
    passed = (
        normalize(behavior["actualStdout"]) == normalize(expected["expected"])
        and behavior["exitCode"] == expected["exitCode"]
    )
    if behavior["status"] != ("passed" if passed else "failed"):
        raise ValueError("Behavior status contradicts recorded observations")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dataset", type=Path)
    parser.add_argument("results", nargs="*", type=Path)
    args = parser.parse_args()
    dataset = load(args.dataset)
    tasks = validate_dataset(dataset)
    for path in args.results:
        validate_result(dataset, load(path))
    print(f"Validated {len(tasks)} tasks and {len(args.results)} result records")


if __name__ == "__main__":
    main()
