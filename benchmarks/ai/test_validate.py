import copy
import unittest
from pathlib import Path

from validate import load, validate_dataset, validate_result


class BenchmarkTests(unittest.TestCase):
    def setUp(self):
        self.dataset = load(Path(__file__).parent / "v1" / "tasks.json")
        validation = dict(schema="xpscript.compiler-result", schemaVersion=1,
                          compilerVersion="test", operation="validate", result="ok",
                          errors=[], diagnosticsTruncated=False, totalDiagnostics=0)
        compilation = dict(validation, operation="compile")
        self.record = dict(schema="xpscript.ai-benchmark-result", schemaVersion=1,
                           datasetVersion=self.dataset["datasetVersion"], taskId="sum",
                           model="fixture", compilerVersion="test",
                           attempts=[dict(source="fixture", compilerResults=[validation, compilation])],
                           behavior=dict(status="passed", actualStdout="15\r\n", exitCode=0))

    def test_seed_dataset(self):
        self.assertEqual(len(validate_dataset(self.dataset)), 8)

    def test_duplicate_id(self):
        self.dataset["tasks"].append(copy.deepcopy(self.dataset["tasks"][0]))
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            validate_dataset(self.dataset)

    def test_pass(self):
        validate_result(self.dataset, self.record)

    def test_wrong_output(self):
        self.record["behavior"]["actualStdout"] = "15 "
        with self.assertRaisesRegex(ValueError, "contradicts"):
            validate_result(self.dataset, self.record)

    def test_wrong_exit_code(self):
        self.record["behavior"]["exitCode"] = 1
        with self.assertRaisesRegex(ValueError, "contradicts"):
            validate_result(self.dataset, self.record)

    def test_failed_behavior(self):
        self.record["behavior"].update(status="failed", actualStdout="14\n")
        validate_result(self.dataset, self.record)

    def test_compile_required(self):
        self.record["attempts"][0]["compilerResults"].pop()
        with self.assertRaisesRegex(ValueError, "successful compilation"):
            validate_result(self.dataset, self.record)

    def test_not_run(self):
        self.record["attempts"][0]["compilerResults"].pop()
        self.record["behavior"] = {"status": "not-run"}
        validate_result(self.dataset, self.record)

    def test_version_mismatch(self):
        self.record["datasetVersion"] = "2.0.0"
        with self.assertRaisesRegex(ValueError, "Dataset version"):
            validate_result(self.dataset, self.record)

    def test_unknown_task(self):
        self.record["taskId"] = "missing"
        with self.assertRaisesRegex(ValueError, "Unknown task"):
            validate_result(self.dataset, self.record)


    def test_structured_diagnostic_repair(self):
        failed = copy.deepcopy(self.record["attempts"][0]["compilerResults"][0])
        failed.update(result="error", totalDiagnostics=1, errors=[dict(
            file="program.xps", line=1, position=1, description="Fixture error",
            severity="error", category="compiler", code="", markedCode="",
            diagnosticCode="XPS1234")])
        self.record["attempts"].insert(0, dict(source="initial", compilerResults=[failed]))
        validate_result(self.dataset, self.record)

    def test_compile_after_failed_validation(self):
        first = self.record["attempts"][0]["compilerResults"][0]
        first.update(result="error", totalDiagnostics=1, errors=[dict(
            file="program.xps", line=1, position=1, description="Fixture error",
            severity="error", category="compiler", code="", markedCode="")])
        with self.assertRaisesRegex(ValueError, "requires successful validation"):
            validate_result(self.dataset, self.record)

    def test_compiler_version_mismatch(self):
        self.record["attempts"][0]["compilerResults"][0]["compilerVersion"] = "other"
        with self.assertRaisesRegex(ValueError, "Compiler version"):
            validate_result(self.dataset, self.record)

    def test_not_run_with_observations(self):
        self.record["behavior"]["status"] = "not-run"
        with self.assertRaisesRegex(ValueError, "Not-run"):
            validate_result(self.dataset, self.record)


if __name__ == "__main__":
    unittest.main()
