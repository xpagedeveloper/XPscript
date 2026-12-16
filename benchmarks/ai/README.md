# XPScript AI benchmark

Independent of compiler regression suites and AI providers.

## Dataset

v1/tasks.json contains natural-language tasks, target labels, required capabilities and expected stdout/exit status. The capability labels describe requirements; stdout alone does not establish that a required API was used.

Use schemas/ai-benchmark.schema.json and schemas/ai-benchmark-result.schema.json. Result records embed the existing compiler-result contract without translating diagnostics. Each attempt contains source and its actual compiler results in chronological order. The first attempt is generation; later attempts are repairs. Preserve the final behavior status separately from compiler success.

## Evaluation protocol

1. Select the dataset version and task ID. Supply the prompt and target to the model, not the expected output.
2. Record generated source and real compiler validation results. Compile only after validation succeeds. Preserve each repair attempt and its diagnostics.
3. Execute only with separate authorization in an isolated environment with restricted filesystem and network access, resource limits and a timeout.
4. Compare exit status and stdout exactly after normalizing CRLF to LF. Do not trim whitespace or infer a pass from compiler success. Record not-run when execution is unavailable.
5. Review capability compliance separately. Never let a model self-certify compiler or behavior success.

Do not store secrets or private project data in source or diagnostics. Keep run records outside the committed dataset.

## Versioning

Task IDs must be unique within a dataset. Preserve published prompts and expected behavior. Add tasks in a new dataset version; changed requirements or expected behavior require a new task ID and version. Keep historical datasets available for longitudinal comparisons.

The initial eight tasks are a seed corpus, not a measured baseline. Expected outputs are specifications, not observed test results. Offline schema and result validation is implemented. A compiler-integrated runner, capability checks and expanded category coverage remain to be implemented.

## Offline validation

From the repository root, using Python 3.10 or later:

```sh
python -m pip install -r benchmarks/ai/requirements.txt
python benchmarks/ai/validate.py benchmarks/ai/v1/tasks.json
python -m unittest discover -s benchmarks/ai -p 'test_*.py'
```

Pass result JSON paths after the dataset path to validate recorded attempts and compare observed stdout and exit codes against the task. This checks record consistency, not authenticity. The validator never runs the compiler, generated programs, or a model. Test records are synthetic fixtures, not measured benchmark results.
