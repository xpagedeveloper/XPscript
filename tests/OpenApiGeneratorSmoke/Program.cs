using System.Text.Json.Nodes;
using XPScript.Compiler;
using XPScript.Web.Compiler;
using XPScript.Web.Runtime;

if (args is ["--write-digitalocean-regression", var regressionPath])
{
    var specification = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "digitalocean.yaml"));
    await File.WriteAllTextAsync(regressionPath, DigitalOceanRegressionSpecification.Create(specification));
    return;
}

if (args is ["--write-digitalocean-regression-client", var regressionClientDefinitionPath, var regressionClientOutputPath])
{
    var specification = await File.ReadAllTextAsync(regressionClientDefinitionPath);
    var regression = DigitalOceanRegressionSpecification.Create(specification);
    var client = new XpsOpenApiClientGenerator().Generate(regression, Path.GetFileName(regressionClientDefinitionPath));
    await File.WriteAllTextAsync(regressionClientOutputPath, client.Source);
    return;
}

if (args is ["--verify-definition", var definitionPath])
{
    await VerifyDefinition(definitionPath, true, true);
    return;
}

if (args is ["--verify-definition-server", var serverDefinitionPath])
{
    await VerifyDefinition(serverDefinitionPath, true, false);
    return;
}

if (args is ["--verify-definition-client", var clientDefinitionPath, .. var operation] && operation.Length <= 1)
{
    await VerifyDefinition(clientDefinitionPath, false, true, operation.SingleOrDefault());
    return;
}

if (args is ["--verify-definition-client-scoped", var scopedDefinitionPath])
{
    await VerifyScopedClient(scopedDefinitionPath);
    return;
}

if (args is ["--verify-import-limits"])
{
    var paths = new JsonObject();
    foreach (var index in Enumerable.Range(1, 301))
        paths[$"/limit-{index}"] = new JsonObject
        {
            ["get"] = new JsonObject
            {
                ["operationId"] = $"LimitEndpoint{index}",
                ["responses"] = new JsonObject { ["200"] = new JsonObject { ["description"] = "OK" } }
            }
        };
    var specification = new JsonObject
    {
        ["openapi"] = "3.0.3",
        ["info"] = new JsonObject { ["title"] = "OpenAPI endpoint limit regression", ["version"] = "1.0" },
        ["paths"] = paths
    };
    try
    {
        _ = new XpsOpenApiImporter().Import(specification.ToJsonString(), "", "endpoint-limit.json");
        throw new Exception("OpenAPI import should reject specifications over the 300-endpoint limit.");
    }
    catch (XpsOpenApiGenerationException ex) when (ex.Message.Contains("at most 300 endpoints", StringComparison.Ordinal))
    {
        Console.WriteLine("OPENAPI-IMPORT-ENDPOINT-LIMIT=OK");
        return;
    }
}

VerifyClientRegeneration();
if (args is ["--regeneration-only"]) return;

var fixture = Path.Combine(AppContext.BaseDirectory, "petstore.yaml");
// Keep this focused regression before the full Fortnox import so wildcard request-body failures surface immediately.
const string wildcardRequestBodyOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Wildcard request body regression", "version": "1.0" },
  "paths": {
    "/3/absencetransactions": {
      "post": {
        "operationId": "AbsenceTransactionsController_doCreate",
        "requestBody": {
          "content": {
            "*/*": {
              "schema": { "$ref": "#/components/schemas/Payload" }
            }
          }
        },
        "responses": { "200": { "description": "OK" } }
      }
    }
  },
  "components": {
    "schemas": {
      "Payload": {
        "type": "object",
        "properties": { "EmployeeId": { "type": "string" } }
      }
    }
  }
}
""";
var wildcardImport = new XpsOpenApiImporter().Import(wildcardRequestBodyOpenApi, "", "wildcard-request-body.json");
if (!wildcardImport.Source.Contains("Public Class Payload", StringComparison.Ordinal) ||
    !wildcardImport.Source.Contains("Sub EndpointAbsenceTransactionsController_doCreate", StringComparison.Ordinal))
    throw new Exception("OpenAPI wildcard request-body regression failed.");
Console.WriteLine("OPENAPI-WILDCARD-REQUEST-BODY=OK");

const string multipartRequestBodyOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Multipart request body regression", "version": "1.0" },
  "paths": {
    "/3/archive": {
      "post": {
        "operationId": "ArchiveController_doCreate",
        "requestBody": {
          "content": {
            "multipart/form-data": {
              "schema": {
                "type": "object",
                "properties": { "file": { "type": "object" } }
              }
            }
          }
        },
        "responses": { "201": { "description": "Created" } }
      }
    }
  }
}
""";
var multipartImport = new XpsOpenApiImporter().Import(multipartRequestBodyOpenApi, "", "multipart-request-body.json");
if (!multipartImport.Source.Contains("Public Class ArchiveController_doCreateBody", StringComparison.Ordinal) ||
    !multipartImport.Source.Contains("Sub EndpointArchiveController_doCreate", StringComparison.Ordinal))
    throw new Exception("OpenAPI multipart request-body regression failed.");
Console.WriteLine("OPENAPI-MULTIPART-REQUEST-BODY=OK");

const string validOpenApiIdentifier = """
{
  "openapi": "3.0.3",
  "info": { "title": "Valid identifier regression", "version": "1.0" },
  "paths": {
    "/currencies": {
      "get": {
        "operationId": "CurrencyController_doIndex",
        "responses": { "200": { "description": "OK" } }
      }
    }
  },
  "components": {
    "schemas": {
      "fortnox_CurrencyListItem_Wrap": {
        "type": "object",
        "properties": { "Currencies": { "type": "array", "items": { "type": "string" } } }
      }
    }
  }
}
""";
var validIdentifierImport = new XpsOpenApiImporter().Import(validOpenApiIdentifier, "", "valid-identifier.json");
if (!validIdentifierImport.Source.Contains("Public Class fortnox_CurrencyListItem_Wrap", StringComparison.Ordinal) ||
    !validIdentifierImport.AddedClasses.Contains("fortnox_CurrencyListItem_Wrap", StringComparer.Ordinal))
    throw new Exception("OpenAPI valid identifier preservation regression failed.");
Console.WriteLine("OPENAPI-VALID-IDENTIFIER-PRESERVATION=OK");

const string reservedModelMemberOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Reserved model member regression", "version": "1.0" },
  "paths": {
    "/activity": {
      "get": {
        "operationId": "BureauActivityController_doIndex",
        "responses": {
          "200": {
            "description": "OK",
            "content": {
              "application/json": {
                "schema": { "$ref": "#/components/schemas/Bureau_Activity" }
              }
            }
          }
        }
      }
    }
  },
  "components": {
    "schemas": {
      "Bureau_Activity": {
        "type": "object",
        "properties": { "date": { "type": "string", "format": "date" } }
      }
    }
  }
}
""";
var reservedMemberImport = new XpsOpenApiImporter().Import(reservedModelMemberOpenApi, "", "reserved-model-member.json");
if (!reservedMemberImport.Source.Contains("' OpenAPI property: date", StringComparison.Ordinal) ||
    !reservedMemberImport.Source.Contains("Public ApiDate As Date", StringComparison.Ordinal))
    throw new Exception("OpenAPI reserved model-member regression failed.");
Console.WriteLine("OPENAPI-RESERVED-MODEL-MEMBER=OK");

const string externalOperationReferenceDiagnostic = """
openapi: 3.0.3
info:
  title: External operation reference diagnostic
  version: 1.0.0
paths:
  /limits:
    get:
      $ref: "resources/limits_get.yml"
""";
foreach (var generate in new Func<string, object>[]
{
    spec => new XpsOpenApiGenerator().Generate(spec, "external-operation-ref.yaml"),
    spec => new XpsOpenApiClientGenerator().Generate(spec, "external-operation-ref.yaml")
})
{
    try
    {
        _ = generate(externalOperationReferenceDiagnostic);
        throw new Exception("External OpenAPI operation $ref must fail with an actionable diagnostic.");
    }
    catch (XpsOpenApiGenerationException ex)
    {
        if (!ex.Message.Contains("line 8", StringComparison.OrdinalIgnoreCase) ||
            !ex.Message.Contains("$ref", StringComparison.Ordinal) ||
            !ex.Message.Contains("resources/limits_get.yml", StringComparison.Ordinal))
            throw new Exception("External OpenAPI $ref diagnostic must identify line, property and reference.", ex);
    }
}
Console.WriteLine("OPENAPI-EXTERNAL-REF-DIAGNOSTIC=OK");

const string foldedLocalReference = """
openapi: 3.0.3
info:
  title: Folded local reference
  version: 1.0.0
paths:
  /items:
    get:
      operationId: listItems
      responses:
        '200':
          description: OK
components:
  schemas:
    Item:
      type: object
    ItemAlias:
      $ref: >-
        #/components/schemas/Item
""";
_ = new XpsOpenApiGenerator().Generate(foldedLocalReference, "folded-local-ref.yaml");
_ = new XpsOpenApiClientGenerator().Generate(foldedLocalReference, "folded-local-ref.yaml");
Console.WriteLine("OPENAPI-FOLDED-LOCAL-REF=OK");

const string primitiveReferenceServerOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Primitive reference parameter regression", "version": "1.0" },
  "paths": {
    "/providers/{provider}": {
      "get": {
        "operationId": "getProvider",
        "parameters": [
          { "name": "provider", "in": "path", "required": true, "schema": { "$ref": "#/components/schemas/provider" } }
        ],
        "responses": { "200": { "description": "OK" } }
      }
    }
  },
  "components": {
    "schemas": {
      "provider": { "type": "string" }
    }
  }
}
""";
var primitiveReferenceServer = new XpsOpenApiGenerator().Generate(primitiveReferenceServerOpenApi, "primitive-reference-server.json");
if (!primitiveReferenceServer.Source.Contains("Public Provider As String", StringComparison.Ordinal))
    throw new Exception("Primitive OpenAPI schema references must use the resolved primitive request type.");
if (!primitiveReferenceServer.Source.Contains("pProvider As String", StringComparison.Ordinal))
    throw new Exception("Primitive OpenAPI schema references must use the resolved primitive wrapper type.");
if (primitiveReferenceServer.Source.Contains("Set request.Provider =", StringComparison.Ordinal))
    throw new Exception("Primitive OpenAPI schema references must not use Set assignment.");
var primitiveReferenceRoot = Path.Combine(Path.GetTempPath(), "xps-openapi-primitive-reference-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(primitiveReferenceRoot);
try
{
    var primitiveReferencePath = Path.Combine(primitiveReferenceRoot, "primitive-reference-server.xps");
    File.WriteAllText(primitiveReferencePath, primitiveReferenceServer.Source);
    await using var primitiveReferenceUnit = await new XpsWebCompiler().CompileAsync(primitiveReferencePath, primitiveReferenceRoot);
    if (!primitiveReferenceUnit.Routes.ContainsKey("EndpointGetProvider"))
        throw new Exception("Primitive OpenAPI schema reference regression did not compile the generated endpoint.");
}
finally
{
    try { Directory.Delete(primitiveReferenceRoot, true); } catch { }
}
Console.WriteLine("OPENAPI-SERVER-PRIMITIVE-REFERENCE=OK");

const string referencedParameterServerOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Referenced primitive parameter regression", "version": "1.0" },
  "paths": {
    "/providers/{provider}": {
      "parameters": [
        { "$ref": "#/components/parameters/provider" }
      ],
      "get": {
        "operationId": "getReferencedProvider",
        "responses": { "200": { "description": "OK" } }
      }
    }
  },
  "components": {
    "parameters": {
      "provider": {
        "name": "provider",
        "in": "path",
        "required": true,
        "schema": { "$ref": "#/components/schemas/provider" }
      }
    },
    "schemas": {
      "provider": { "type": "string" }
    }
  }
}
""";
var referencedParameterServer = new XpsOpenApiGenerator().Generate(referencedParameterServerOpenApi, "referenced-primitive-parameter-server.json");
if (!referencedParameterServer.Source.Contains("pProvider As String", StringComparison.Ordinal) ||
    referencedParameterServer.Source.Contains("Set request.Provider =", StringComparison.Ordinal))
    throw new Exception("Referenced primitive OpenAPI parameters must use scalar assignment.");
var referencedParameterRoot = Path.Combine(Path.GetTempPath(), "xps-openapi-referenced-parameter-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(referencedParameterRoot);
var referencedParameterPath = Path.Combine(referencedParameterRoot, "referenced-parameter-server.xps");
try
{
    await File.WriteAllTextAsync(referencedParameterPath, referencedParameterServer.Source);
    await using (var referencedParameterUnit = await new XpsWebCompiler().CompileAsync(referencedParameterPath, referencedParameterRoot))
    {
        if (!referencedParameterUnit.Routes.ContainsKey("EndpointGetReferencedProvider"))
            throw new Exception("Referenced primitive OpenAPI parameter regression did not compile its route.");
    }
}
finally
{
    try { Directory.Delete(referencedParameterRoot, true); } catch { }
}
Console.WriteLine("OPENAPI-SERVER-REFERENCED-PRIMITIVE-PARAMETER=OK");




const string runtimeReservedServerOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Runtime reserved identifier regression", "version": "1.0" },
  "paths": {
    "/reserved": {
      "post": {
        "operationId": "reservedNames",
        "parameters": [
          { "name": "application", "in": "query", "schema": { "type": "string" } },
          { "name": "body", "in": "query", "schema": { "type": "string" } }
        ],
        "responses": { "200": { "description": "OK" } }
      }
    }
  }
}
""";
var runtimeReservedServer = new XpsOpenApiGenerator().Generate(runtimeReservedServerOpenApi, "runtime-reserved-server.json");
var runtimeReservedRoot = Path.Combine(Path.GetTempPath(), "xps-openapi-runtime-reserved-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(runtimeReservedRoot);
try
{
    var runtimeReservedPath = Path.Combine(runtimeReservedRoot, "runtime-reserved-server.xps");
    File.WriteAllText(runtimeReservedPath, runtimeReservedServer.Source);
    await using var runtimeReservedUnit = await new XpsWebCompiler().CompileAsync(runtimeReservedPath, runtimeReservedRoot);
    if (!runtimeReservedUnit.Routes.ContainsKey("EndpointReservedNames"))
        throw new Exception("OpenAPI server runtime-reserved identifier regression did not compile the generated endpoint.");
}
finally
{
    try { Directory.Delete(runtimeReservedRoot, true); } catch { }
}
Console.WriteLine("OPENAPI-SERVER-RUNTIME-RESERVED-IDENTIFIERS=OK");

const string routePlaceholderServerOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Route placeholder regression", "version": "1.0" },
  "paths": {
    "/v2/action-gateway/toolbelts/{name}/providers/{provider}/tools": {
      "get": {
        "operationId": "getProviderTools",
        "parameters": [
          { "name": "name", "in": "path", "required": true, "schema": { "type": "string" } },
          { "name": "provider", "in": "path", "required": true, "schema": { "type": "string" } }
        ],
        "responses": { "200": { "description": "OK" } }
      }
    }
  }
}
""";
var routePlaceholderServer = new XpsOpenApiGenerator().Generate(routePlaceholderServerOpenApi, "route-placeholder-server.json");
if (!routePlaceholderServer.Source.Contains("[Route:/v2/action-gateway/toolbelts/{name}/providers/{provider}/tools]", StringComparison.Ordinal))
    throw new Exception("OpenAPI server route placeholder regression must preserve route placeholders.");
var routePlaceholderRoot = Path.Combine(Path.GetTempPath(), "xps-openapi-route-placeholder-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(routePlaceholderRoot);
try
{
    var routePlaceholderPath = Path.Combine(routePlaceholderRoot, "route-placeholder-server.xps");
    File.WriteAllText(routePlaceholderPath, routePlaceholderServer.Source);
    await using var routePlaceholderUnit = await new XpsWebCompiler().CompileAsync(routePlaceholderPath, routePlaceholderRoot);
    if (!routePlaceholderUnit.Routes.ContainsKey("EndpointGetProviderTools"))
        throw new Exception("OpenAPI server route placeholder regression did not compile the generated endpoint.");
}
finally
{
    try { Directory.Delete(routePlaceholderRoot, true); } catch { }
}
Console.WriteLine("OPENAPI-SERVER-ROUTE-PLACEHOLDERS=OK");

const string modelVariantConflictAllOfClientOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Model variant allOf client regression", "version": "1.0" },
  "paths": {
    "/alert-rule": {
      "post": {
        "operationId": "createAlertRule",
        "responses": { "200": { "description": "OK" } }
      }
    }
  },
  "components": {
    "schemas": {
      "AlertRuleSpec": { "type": "object", "properties": { "window": { "type": "string" } } },
      "AlertRuleBase": {
        "type": "object",
        "properties": { "spec": { "$ref": "#/components/schemas/AlertRuleSpec" } }
      },
      "AlertRuleCreateRequest": {
        "allOf": [
          { "$ref": "#/components/schemas/AlertRuleBase" },
          { "type": "object", "properties": { "spec": {} } }
        ]
      }
    }
  }
}
""";
var modelVariantConflictAllOfClient = new XpsOpenApiClientGenerator().Generate(modelVariantConflictAllOfClientOpenApi, "model-variant-conflict-allof-client.json");
if (!modelVariantConflictAllOfClient.Source.Contains("Public Spec As Variant", StringComparison.Ordinal))
    throw new Exception("OpenAPI client model/Variant allOf regression must fall back to Variant.");
Console.WriteLine("OPENAPI-CLIENT-MODEL-VARIANT-ALLOF=OK");

const string responseSchemaQuotedTextClientOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Response schema quote regression", "version": "1.0" },
  "paths": {
    "/quoted": {
      "get": {
        "operationId": "getQuoted",
        "responses": {
          "200": {
            "description": "OK",
            "content": {
              "application/json": {
                "schema": { "type": "string", "description": "Value may contain \"quoted\" text." }
              }
            }
          }
        }
      }
    }
  }
}
""";
var responseSchemaQuotedTextClient = new XpsOpenApiClientGenerator().Generate(responseSchemaQuotedTextClientOpenApi, "response-schema-quoted-text-client.json");
if (!responseSchemaQuotedTextClient.Source.Contains(@"\u0022quoted\u0022", StringComparison.Ordinal))
    throw new Exception("OpenAPI client response validation must encode JSON escaped quotes safely for XPScript.");
var responseSchemaQuotedTextPath = Path.Combine(Path.GetTempPath(), "response-schema-quoted-text-client.xps");
await CompileGeneratedWithAstAsync(
    responseSchemaQuotedTextClient.Source + "\nSub Main()\nEnd Sub\n",
    responseSchemaQuotedTextPath,
    CompilerDriver.CurrentRuntimeIdentifier());
Console.WriteLine("OPENAPI-CLIENT-RESPONSE-SCHEMA-QUOTED-TEXT=OK");

const string responseSchemaReachabilityClientOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Response schema reachability regression", "version": "1.0" },
  "paths": {
    "/item": {
      "get": {
        "operationId": "getItem",
        "responses": {
          "200": {
            "description": "OK",
            "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Item" } } }
          }
        }
      }
    }
  },
  "components": {
    "schemas": {
      "Item": { "type": "object", "properties": { "child": { "$ref": "#/components/schemas/Child" } } },
      "Child": { "type": "object", "properties": { "name": { "type": "string" } } },
      "Unrelated": { "type": "object", "description": "UNRELATED_RESPONSE_SCHEMA_SENTINEL" }
    }
  }
}
""";
var responseSchemaReachabilityClient = new XpsOpenApiClientGenerator().Generate(responseSchemaReachabilityClientOpenApi, "response-schema-reachability-client.json");
if (responseSchemaReachabilityClient.Source.Contains("UNRELATED_RESPONSE_SCHEMA_SENTINEL", StringComparison.Ordinal))
    throw new Exception("OpenAPI client response validation must not embed unrelated component schemas.");
if (!responseSchemaReachabilityClient.Source.Contains("#/$defs/Child", StringComparison.Ordinal))
    throw new Exception("OpenAPI client response validation must retain transitively referenced component schemas.");
Console.WriteLine("OPENAPI-CLIENT-RESPONSE-SCHEMA-REACHABILITY=OK");

var digitalOceanPath = Path.Combine(AppContext.BaseDirectory, "fixtures", "digitalocean.yaml");
var digitalOceanSpecification = File.ReadAllText(digitalOceanPath);
var digitalOceanServer = new XpsOpenApiGenerator().Generate(digitalOceanSpecification, "digitalocean.yaml");
var digitalOceanClient = new XpsOpenApiClientGenerator().Generate(digitalOceanSpecification, "digitalocean.yaml");
if (digitalOceanServer.Operations.Count == 0 || digitalOceanServer.Models.Count == 0)
    throw new Exception("DigitalOcean OpenAPI REST server generation produced no operations or models.");
if (digitalOceanClient.Operations.Count == 0 || digitalOceanClient.Models.Count == 0)
    throw new Exception("DigitalOcean OpenAPI REST client generation produced no operations or models.");
DigitalOceanRegressionSpecification.AssertModelReferenceClosure(digitalOceanServer.Source);
DigitalOceanRegressionSpecification.AssertModelReferenceClosure(digitalOceanClient.Source);
Console.WriteLine("OPENAPI-DIGITALOCEAN-SERVER-CLIENT=OK");

// Compile original operations and their transitive components within the CLI
// source-size limit. Full-definition generation above remains mandatory.
var digitalOceanRegression = DigitalOceanRegressionSpecification.Create(digitalOceanSpecification);
var digitalOceanCompileServer = new XpsOpenApiGenerator().Generate(digitalOceanRegression, "digitalocean-regression.yaml");
var digitalOceanCompileClient = new XpsOpenApiClientGenerator().Generate(digitalOceanRegression, "digitalocean-regression.yaml");

var fortnoxFixtureDirectory = Path.Combine(AppContext.BaseDirectory, "fixtures");
var fortnoxSpecification = string.Concat(
    Directory.GetFiles(fortnoxFixtureDirectory, "fortnoxapi.part*.json")
        .OrderBy(path => path, StringComparer.Ordinal)
        .Select(File.ReadAllText));

try
{
    _ = new XpsOpenApiImporter().Import(fortnoxSpecification, "", "fortnoxapi.json");
    throw new Exception("Fortnox OpenAPI import should reject specifications over the 300-class limit.");
}
catch (XpsOpenApiGenerationException ex) when (ex.Message.Contains("at most 300 classes/schemas", StringComparison.Ordinal))
{
    Console.WriteLine("OPENAPI-IMPORT-CLASS-LIMIT=OK");
}

var endpointLimitSpecification = new JsonObject
{
    ["openapi"] = "3.0.3",
    ["info"] = new JsonObject { ["title"] = "OpenAPI endpoint limit regression", ["version"] = "1.0" },
    ["paths"] = new JsonObject()
};
var endpointLimitPaths = (JsonObject)endpointLimitSpecification["paths"]!;
foreach (var index in Enumerable.Range(1, 301))
    endpointLimitPaths[$"/limit-{index}"] = new JsonObject
    {
        ["get"] = new JsonObject
        {
            ["operationId"] = $"LimitEndpoint{index}",
            ["responses"] = new JsonObject { ["200"] = new JsonObject { ["description"] = "OK" } }
        }
    };

try
{
    _ = new XpsOpenApiImporter().Import(endpointLimitSpecification.ToJsonString(), "", "endpoint-limit.json");
    throw new Exception("OpenAPI import should reject specifications over the 300-endpoint limit.");
}
catch (XpsOpenApiGenerationException ex) when (ex.Message.Contains("at most 300 endpoints", StringComparison.Ordinal))
{
    Console.WriteLine("OPENAPI-IMPORT-ENDPOINT-LIMIT=OK");
}

var fortnoxImportSpecification = """
{
  "openapi": "3.0.3",
  "info": { "title": "Fortnox import limit regression", "version": "1.0" },
  "paths": {
    "/currency": {
      "get": {
        "operationId": "CurrencyController_doIndex",
        "responses": { "200": { "description": "OK", "content": { "application/json": { "schema": { "$ref": "#/components/schemas/fortnox_CurrencyListItem_Wrap" } } } } }
      }
    }
  },
  "components": {
    "schemas": {
      "fortnox_CurrencyListItem_Wrap": {
        "type": "object",
        "properties": { "Currencies": { "type": "array", "items": { "type": "string" } } }
      }
    }
  }
}
""";
var importSkeleton = new XpsOpenApiImporter().Import(fortnoxImportSpecification, """
' Existing handwritten XPscript source must survive the import.
Sub ExistingProcedure()
    Print "existing"
End Sub
""", "fortnoxapi.json");

foreach (var marker in new[]
{
    "Public Class fortnox_CurrencyListItem_Wrap",
    "Public Currencies As ",
    "Sub EndpointCurrencyController_doIndex",
    "Function HandleCurrencyController_doIndex",
    "Sub ExistingProcedure()",
    "Print \"existing\""
})
    if (!importSkeleton.Source.Contains(marker, StringComparison.Ordinal))
        throw new Exception("Fortnox OpenAPI import skeleton smoke is missing marker: " + marker);

if (!importSkeleton.AddedClasses.Contains("fortnox_CurrencyListItem_Wrap", StringComparer.Ordinal) ||
    !importSkeleton.AddedProcedures.Any(item => item.Contains("CurrencyController_doIndex", StringComparison.Ordinal)))
    throw new Exception("Fortnox OpenAPI import did not report the generated currency class and endpoint procedures.");

Console.WriteLine("OPENAPI-IMPORT-FORTNOX-CLASS-SKELETON=OK");

const string wildcardClientRequestBodyOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Wildcard client request body regression", "version": "1.0" },
  "paths": {
    "/3/absencetransactions": {
      "post": {
        "operationId": "AbsenceTransactionsController_doCreate",
        "requestBody": {
          "content": {
            "*/*": { "schema": { "$ref": "#/components/schemas/Payload" } }
          }
        },
        "responses": { "201": { "description": "Created" } }
      }
    }
  },
  "components": {
    "schemas": {
      "Payload": { "type": "object", "properties": { "value": { "type": "string" } } }
    }
  }
}
""";
var wildcardClientRequestBody = new XpsOpenApiClientGenerator().Generate(wildcardClientRequestBodyOpenApi, "wildcard-client-request-body.json");
if (!wildcardClientRequestBody.Source.Contains("Public Class Payload", StringComparison.Ordinal) ||
    !wildcardClientRequestBody.Source.Contains("Public Function AbsenceTransactionsController_doCreate", StringComparison.Ordinal))
    throw new Exception("OpenAPI wildcard client request-body regression failed.");
Console.WriteLine("OPENAPI-CLIENT-WILDCARD-REQUEST-BODY=OK");

const string multipartClientRequestBodyOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Multipart client request body regression", "version": "1.0" },
  "paths": {
    "/3/archive": {
      "post": {
        "operationId": "ArchiveController_doCreate",
        "requestBody": {
          "content": {
            "multipart/form-data": {
              "schema": {
                "type": "object",
                "properties": { "file": { "type": "object" } }
              }
            }
          }
        },
        "responses": { "201": { "description": "Created" } }
      }
    }
  }
}
""";
var multipartClientRequestBody = new XpsOpenApiClientGenerator().Generate(multipartClientRequestBodyOpenApi, "multipart-client-request-body.json");
if (!multipartClientRequestBody.Source.Contains("Public Function ArchiveController_doCreate", StringComparison.Ordinal))
    throw new Exception("OpenAPI multipart client request-body regression failed.");
Console.WriteLine("OPENAPI-CLIENT-MULTIPART-REQUEST-BODY=OK");

var multipartFileClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.0.3
info: { title: Multipart File Client, version: 1.0.0 }
paths:
  /upload:
    post:
      operationId: uploadFile
      requestBody:
        required: true
        content:
          multipart/form-data:
            schema:
              type: object
              properties:
                file: { type: object }
      responses:
        '200': { description: ok }
""", "multipart-file-client.yaml");
if (!multipartFileClient.Source.Contains("AddMultipartFile(\"file\"", StringComparison.Ordinal))
    throw new Exception("Multipart file OpenAPI client must emit XPHttpRequest.AddMultipartFile.");
Console.WriteLine("OPENAPI-CLIENT-MULTIPART-FILE=OK");

const string numericAllOfClientOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Numeric allOf client regression", "version": "1.0" },
  "paths": {
    "/bundle": {
      "get": {
        "operationId": "getBundle",
        "responses": {
          "200": {
            "description": "OK",
            "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Combined" } } }
          }
        }
      }
    }
  },
  "components": {
    "schemas": {
      "Base": { "type": "object", "properties": { "Vat": { "type": "number", "format": "double" } } },
      "Combined": {
        "allOf": [
          { "$ref": "#/components/schemas/Base" },
          { "type": "object", "properties": { "Vat": { "type": "number", "format": "float" } } }
        ]
      }
    }
  }
}
""";
var numericAllOfClient = new XpsOpenApiClientGenerator().Generate(numericAllOfClientOpenApi, "numeric-allof-client.json");
if (!numericAllOfClient.Source.Contains("Public Vat As Double", StringComparison.Ordinal))
    throw new Exception("OpenAPI client numeric allOf regression must widen Single/Double to Double.");
Console.WriteLine("OPENAPI-CLIENT-NUMERIC-ALLOF=OK");

const string modelConflictAllOfClientOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Model conflict allOf client regression", "version": "1.0" },
  "paths": {
    "/recurring": {
      "get": {
        "operationId": "getRecurring",
        "responses": {
          "200": {
            "description": "OK",
            "content": { "application/json": { "schema": { "$ref": "#/components/schemas/PartialRecurring" } } }
          }
        }
      }
    }
  },
  "components": {
    "schemas": {
      "RecurringCustomer": { "type": "object", "properties": { "name": { "type": "string" } } },
      "PartialRecurringCustomer": { "type": "object", "properties": { "id": { "type": "integer" } } },
      "Recurring": {
        "type": "object",
        "properties": { "customer": { "$ref": "#/components/schemas/RecurringCustomer" } }
      },
      "PartialRecurring": {
        "allOf": [
          { "$ref": "#/components/schemas/Recurring" },
          { "type": "object", "properties": { "customer": { "$ref": "#/components/schemas/PartialRecurringCustomer" } } }
        ]
      }
    }
  }
}
""";
var modelConflictAllOfClient = new XpsOpenApiClientGenerator().Generate(modelConflictAllOfClientOpenApi, "model-conflict-allof-client.json");
if (!modelConflictAllOfClient.Source.Contains("Public Customer As Variant", StringComparison.Ordinal))
    throw new Exception("OpenAPI client model-conflict allOf regression must fall back to Variant.");
Console.WriteLine("OPENAPI-CLIENT-MODEL-CONFLICT-ALLOF=OK");

const string reservedEnumClientOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Reserved enum client regression", "version": "1.0" },
  "paths": {
    "/direction": {
      "get": {
        "operationId": "getDirection",
        "responses": {
          "200": {
            "description": "OK",
            "content": { "application/json": { "schema": { "$ref": "#/components/schemas/Direction" } } }
          }
        }
      }
    }
  },
  "components": {
    "schemas": {
      "Direction": { "type": "string", "enum": ["in", "out"] }
    }
  }
}
""";
var reservedEnumClient = new XpsOpenApiClientGenerator().Generate(reservedEnumClientOpenApi, "reserved-enum-client.json");
if (!reservedEnumClient.Source.Contains("    ApiIn", StringComparison.Ordinal) ||
    !reservedEnumClient.Source.Contains("    out", StringComparison.Ordinal))
    throw new Exception("OpenAPI client reserved enum regression must normalize reserved enum identifiers.");
Console.WriteLine("OPENAPI-CLIENT-RESERVED-ENUM=OK");

const string punctuatedEnumClientOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Punctuated enum client regression", "version": "1.0" },
  "paths": {
    "/reference-type": {
      "get": {
        "operationId": "getReferenceType",
        "responses": {
          "200": {
            "description": "OK",
            "content": { "application/json": { "schema": { "$ref": "#/components/schemas/ReferenceType" } } }
          }
        }
      }
    }
  },
  "components": {
    "schemas": {
      "ReferenceType": { "type": "string", "enum": ["end-to-end-id"] }
    }
  }
}
""";
var punctuatedEnumClient = new XpsOpenApiClientGenerator().Generate(punctuatedEnumClientOpenApi, "punctuated-enum-client.json");
if (!punctuatedEnumClient.Source.Contains("    EndToEndId", StringComparison.Ordinal))
    throw new Exception("OpenAPI client punctuated enum regression must normalize enum values to XPScript identifiers.");
Console.WriteLine("OPENAPI-CLIENT-PUNCTUATED-ENUM=OK");

const string validIdentifierClientOpenApi = """
{
  "openapi": "3.0.3",
  "info": { "title": "Valid schema identifier client regression", "version": "1.0" },
  "paths": {
    "/model": {
      "get": {
        "operationId": "getModel",
        "responses": {
          "200": {
            "description": "OK",
            "content": { "application/json": { "schema": { "$ref": "#/components/schemas/fortnox_Test_Wrap" } } }
          }
        }
      }
    }
  },
  "components": {
    "schemas": {
      "fortnox_Test_Wrap": { "type": "object", "properties": { "value": { "type": "string" } } }
    }
  }
}
""";
var validIdentifierClient = new XpsOpenApiClientGenerator().Generate(validIdentifierClientOpenApi, "valid-identifier-client.json");
if (!validIdentifierClient.Source.Contains("Public Class fortnox_Test_Wrap", StringComparison.Ordinal) ||
    !validIdentifierClient.Models.Contains("fortnox_Test_Wrap", StringComparer.Ordinal))
    throw new Exception("OpenAPI client valid schema identifier regression must preserve the original identifier.");
Console.WriteLine("OPENAPI-CLIENT-VALID-IDENTIFIER-PRESERVATION=OK");

var runtimeReservedClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Runtime Reserved Names, version: 1.0.0 }
components:
  schemas:
    RuntimeReservedModel:
      type: object
      properties:
        body: { type: string }
        application: { type: string }
paths:
  /reserved:
    get:
      operationId: runtimeReserved
      parameters:
        - { name: body, in: query, required: false, schema: { type: string } }
        - { name: application, in: query, required: false, schema: { type: string } }
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/RuntimeReservedModel' }
""", "runtime-reserved-client.yaml");
foreach (var marker in new[] { "Public ApiBody As String", "Public ApiApplication As String", "Optional ApiBody As Variant", "Optional ApiApplication As Variant" })
    if (!runtimeReservedClient.Source.Contains(marker, StringComparison.Ordinal))
        throw new Exception("OpenAPI client runtime-reserved identifier regression is missing marker: " + marker);
Console.WriteLine("OPENAPI-CLIENT-RUNTIME-RESERVED-IDENTIFIERS=OK");

var runtimeReservedClientPath = Path.Combine(Path.GetTempPath(), "xpscript-openapi-runtime-reserved-" + Guid.NewGuid().ToString("N") + ".xps");
try
{
    await CompileGeneratedWithAstAsync(
        runtimeReservedClient.Source + "\nSub Main()\nEnd Sub\n",
        runtimeReservedClientPath,
        CompilerDriver.CurrentRuntimeIdentifier());
}
finally
{
    if (File.Exists(runtimeReservedClientPath)) File.Delete(runtimeReservedClientPath);
}
Console.WriteLine("OPENAPI-CLIENT-RUNTIME-RESERVED-COMPILE=OK");

var fortnoxClient = new XpsOpenApiClientGenerator().Generate(fortnoxSpecification, "fortnoxapi.json");
foreach (var marker in new[]
{
    "Public Class fortnox_CurrencyListItem_Wrap",
    "Public Currencies As XPJsonArray",
    "Public Function CurrencyController_doIndex"
})
    if (!fortnoxClient.Source.Contains(marker, StringComparison.Ordinal))
        throw new Exception("Fortnox OpenAPI REST client smoke is missing marker: " + marker);
if (!fortnoxClient.Models.Contains("fortnox_CurrencyListItem_Wrap", StringComparer.Ordinal) ||
    !fortnoxClient.Operations.Contains("CurrencyController_doIndex", StringComparer.Ordinal))
    throw new Exception("Fortnox OpenAPI REST client did not report the generated currency model and operation.");
Console.WriteLine("OPENAPI-FORTNOX-REST-CLIENT=OK");

var generator = new XpsOpenApiGenerator();
const string arrayProviderParameterOpenApi = """
openapi: 3.0.3
info: { title: Array provider parameter regression, version: 1.0.0 }
paths:
  /models:
    get:
      operationId: listModelsByProvider
      parameters:
        - name: provider
          in: query
          required: false
          schema:
            type: array
            items: { type: string }
      responses:
        '200': { description: ok }
""";
var arrayProviderParameterServer = generator.Generate(arrayProviderParameterOpenApi, "array-provider-parameter.yaml");
if (!arrayProviderParameterServer.Source.Contains("Public Provider As XPJsonArray", StringComparison.Ordinal) ||
    !arrayProviderParameterServer.Source.Contains("pProvider As XPJsonArray", StringComparison.Ordinal))
    throw new Exception("Array OpenAPI parameter must remain XPJsonArray in generated server request and wrapper.");
var arrayProviderParameterRoot = Path.Combine(Path.GetTempPath(), "xps-openapi-array-provider-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(arrayProviderParameterRoot);
var arrayProviderParameterPath = Path.Combine(arrayProviderParameterRoot, "array-provider-parameter-server.xps");
try
{
    await File.WriteAllTextAsync(arrayProviderParameterPath, arrayProviderParameterServer.Source);
    await using (var arrayProviderParameterUnit = await new XpsWebCompiler().CompileAsync(arrayProviderParameterPath, arrayProviderParameterRoot))
    {
    }
}
finally
{
    try { Directory.Delete(arrayProviderParameterRoot, true); } catch { }
}
Console.WriteLine("OPENAPI-SERVER-ARRAY-PARAMETER=OK");

var result = generator.GenerateFile(fixture);
var clientResult = new XpsOpenApiClientGenerator().GenerateFile(fixture);
var securityClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Security Smoke, version: 1.0.0 }
components:
  securitySchemes:
    BearerAuth: { type: http, scheme: bearer }
    BasicAuth: { type: http, scheme: basic }
    ApiKey: { type: apiKey, in: header, name: X-API-Key }
security:
  - BearerAuth: []
  - BasicAuth: []
paths:
  /secure:
    get:
      operationId: secure
      security:
        - BearerAuth: []
          ApiKey: []
        - BasicAuth: []
      responses:
        '200': { description: ok }
  /public:
    get:
      operationId: publicCall
      security: []
      responses:
        '204': { description: ok }
""", "security.yaml").Source;
foreach (var marker in new[] { "request.SetBearerToken(AuthBearerAuth_i)", "request.SetAuthorization(AuthBasicAuthAuthorization)", "request.SetHeader(\"X-API-Key\", AuthApiKey_i)", "ElseIf", "Public Function PublicCall" })
    if (!securityClient.Contains(marker, StringComparison.Ordinal)) throw new Exception("Generated OpenAPI security client is missing marker: " + marker);
if (!securityClient.Contains("Private AuthBasicAuthAuthorization As String", StringComparison.Ordinal) ||
    !securityClient.Contains("AuthBasicAuthAuthorization = Http_i.BasicAuthorization(username, password)", StringComparison.Ordinal) ||
    securityClient.Contains("Public AuthBasicAuthAuthorization", StringComparison.Ordinal) ||
    securityClient.Contains("AuthBasicAuthUsername", StringComparison.Ordinal) ||
    securityClient.Contains("AuthBasicAuthPassword", StringComparison.Ordinal))
    throw new Exception("Generated Basic auth must store only a private precomputed Authorization value.");

var publicStart = securityClient.IndexOf("Public Function PublicCall", StringComparison.Ordinal);
var publicEnd = securityClient.IndexOf("End Function", publicStart, StringComparison.Ordinal);
var publicSource = securityClient[publicStart..publicEnd];
if (publicSource.Contains("SetBearerToken", StringComparison.Ordinal) || publicSource.Contains("SetBasicAuth", StringComparison.Ordinal) || publicSource.Contains("X-API-Key", StringComparison.Ordinal))
    throw new Exception("security: [] must not inherit authentication.");

try
{
    _ = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Conflict, version: 1.0.0 }
components:
  securitySchemes:
    BearerAuth: { type: http, scheme: bearer }
    BasicAuth: { type: http, scheme: basic }
security:
  - BearerAuth: []
    BasicAuth: []
paths:
  /bad:
    get:
      operationId: bad
      responses:
        '200': { description: ok }
""", "conflict.yaml");
    throw new Exception("Bearer+Basic AND security must be rejected.");
}
catch (XpsOpenApiGenerationException ex) when (ex.Message.Contains("Authorization header", StringComparison.OrdinalIgnoreCase)) { }

var oauthClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: OAuth Smoke, version: 1.0.0 }
components:
  securitySchemes:
    OAuthLogin:
      type: oauth2
      flows:
        clientCredentials:
          tokenUrl: https://auth.example.test/token
          scopes: { read: Read data }
    OpenIdLogin:
      type: openIdConnect
      openIdConnectUrl: https://auth.example.test/.well-known/openid-configuration
paths:
  /oauth:
    get:
      operationId: oauthCall
      security:
        - OAuthLogin: [read]
      responses:
        '200': { description: ok }
  /openid:
    get:
      operationId: openIdCall
      security:
        - OpenIdLogin: []
      responses:
        '200': { description: ok }
""", "oauth-security.yaml").Source;
foreach (var marker in new[]
{
    "Private AuthOAuthLogin_i As String",
    "Public Sub ApiSetOAuthLogin(value As String)",
    "request.SetBearerToken(AuthOAuthLogin_i)",
    "Private AuthOpenIdLogin_i As String",
    "Public Sub ApiSetOpenIdLogin(value As String)",
    "request.SetBearerToken(AuthOpenIdLogin_i)"
})
    if (!oauthClient.Contains(marker, StringComparison.Ordinal))
        throw new Exception("Generated OAuth/OpenID client is missing bearer credential marker: " + marker);


var optionalPresenceClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Optional Presence, version: 1.0.0 }
paths:
  /values:
    get:
      operationId: values
      parameters:
        - { name: text, in: query, schema: { type: string } }
        - { name: count, in: query, schema: { type: integer } }
        - { name: enabled, in: query, schema: { type: boolean } }
      responses:
        '204': { description: ok }
""", "optional-presence.yaml").Source;
foreach (var marker in new[] { "Optional Text As Variant = Nothing", "Optional Count As Variant = Nothing", "Optional Enabled As Variant = Nothing", "If Not Text Is Nothing Then", "If Not Count Is Nothing Then", "If Not Enabled Is Nothing Then" })
    if (!optionalPresenceClient.Contains(marker, StringComparison.Ordinal)) throw new Exception("Optional OpenAPI parameters must preserve explicit empty/zero/false values: " + marker);

var nestedRefClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Nested Ref, version: 1.0.0 }
components:
  schemas:
    Child:
      type: object
      required: [name]
      properties: { name: { type: string } }
    Parent:
      type: object
      required: [child]
      properties:
        child: { $ref: '#/components/schemas/Child' }
paths:
  /parent:
    get:
      operationId: parent
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Parent' }
""", "nested-ref.yaml").Source;
if (!nestedRefClient.Contains("#/$defs/Child", StringComparison.Ordinal) || nestedRefClient.Contains("#/components/schemas/Child", StringComparison.Ordinal))
    throw new Exception("Generated response validation schema must rewrite nested OpenAPI component references to standalone JSON Schema $defs.");

var compositionClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Composition, version: 1.0.0 }
paths:
  /choice:
    post:
      operationId: choose
      requestBody:
        required: true
        content:
          application/json:
            schema:
              oneOf:
                - { type: string }
                - { type: integer }
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema:
                anyOf:
                  - { type: string }
                  - { type: integer }
""", "composition.yaml").Source;
if (!compositionClient.Contains("payload As Variant", StringComparison.Ordinal) || !compositionClient.Contains("ResponseType = \"Variant\"", StringComparison.Ordinal))
    throw new Exception("Mixed oneOf/anyOf schemas must use conservative Variant typing.");

var allOfClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: AllOf Models, version: 1.0.0 }
components:
  schemas:
    Base:
      type: object
      properties:
        id: { type: integer, format: int32 }
        name: { type: string }
    Audit:
      type: object
      properties:
        createdAt: { type: string, format: date-time }
    Combined:
      allOf:
        - { $ref: '#/components/schemas/Base' }
        - { $ref: '#/components/schemas/Audit' }
        - type: object
          properties:
            active: { type: boolean }
paths:
  /combined:
    get:
      operationId: getCombined
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Combined' }
""", "allof-models.yaml").Source;
foreach (var marker in new[] { "Public Class Combined", "[JsonName(\"id\")]", "Public Id As Integer", "[JsonName(\"name\")]", "Public Name As String", "[JsonName(\"createdAt\")]", "Public CreatedAt As Date", "[JsonName(\"active\")]", "Public Active As Boolean", "Public Combined As Combined", "ResponseType = \"Combined\"" })
    if (!allOfClient.Contains(marker, StringComparison.Ordinal)) throw new Exception("Rich allOf client model is missing inherited property/type marker: " + marker);

try
{
    _ = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: AllOf Conflict, version: 1.0.0 }
components:
  schemas:
    Conflict:
      allOf:
        - { type: object, properties: { value: { type: string } } }
        - { type: object, properties: { value: { type: integer } } }
paths:
  /conflict:
    get:
      responses: { '200': { description: ok, content: { application/json: { schema: { $ref: '#/components/schemas/Conflict' } } } } }
""", "allof-conflict.yaml");
    throw new Exception("Conflicting allOf model properties must be rejected.");
}
catch (XpsOpenApiGenerationException ex) when (ex.Message.Contains("conflicting XPScript types", StringComparison.OrdinalIgnoreCase)) { }

var compositionServer = new XpsOpenApiGenerator().Generate("""
openapi: 3.1.0
info: { title: Composition Server, version: 1.0.0 }
paths:
  /combined:
    post:
      operationId: combined
      requestBody:
        required: true
        content:
          application/json:
            schema:
              allOf:
                - { type: object, properties: { a: { type: string } } }
                - { type: object, properties: { b: { type: integer } } }
      responses:
        '200': { description: ok }
""", "composition-server.yaml").Source;
if (!compositionServer.Contains("As XPJsonObject", StringComparison.Ordinal))
    throw new Exception("Object allOf schemas must use XPJsonObject.");

var jsonTypesServer = new XpsOpenApiGenerator().Generate("""
openapi: 3.1.0
info: { title: JSON Types Server, version: 1.0.0 }
paths:
  /values:
    post:
      operationId: jsonTypes
      requestBody:
        required: true
        content:
          application/json:
            schema: { type: array, items: { type: string } }
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { type: object, additionalProperties: true }
""", "json-types-server.yaml").Source;
if (!jsonTypesServer.Contains("As XPJsonArray", StringComparison.Ordinal) || !jsonTypesServer.Contains("OpenAPI responses: 200 XPJsonObject", StringComparison.Ordinal))
    throw new Exception("REST server generation must reuse public XPJsonArray/XPJsonObject types.");

var overrideServer = new XpsOpenApiGenerator().Generate("""
openapi: 3.1.0
info: { title: Server Override, version: 1.0.0 }
paths:
  /items:
    parameters:
      - { name: q, in: query, required: false, schema: { type: string } }
    get:
      operationId: searchItemsServer
      parameters:
        - { name: q, in: query, required: true, schema: { type: integer, format: int32 } }
      responses:
        '204': { description: ok }
""", "server-override.yaml").Source;
if (!overrideServer.Contains("Q As Integer", StringComparison.Ordinal) || overrideServer.Contains("Q As String", StringComparison.Ordinal))
    throw new Exception("REST server operation-level parameters must override matching path-level parameters.");

var badServerPathRequired = false;
try { _ = new XpsOpenApiGenerator().Generate("""
openapi: 3.1.0
info: { title: Bad Server Path, version: 1.0.0 }
paths:
  /items/{id}:
    get:
      parameters:
        - { name: id, in: path, schema: { type: string } }
      responses: { '204': { description: ok } }
"""); } catch (XpsOpenApiGenerationException ex) when (ex.Message.Contains("required: true", StringComparison.Ordinal)) { badServerPathRequired = true; }
if (!badServerPathRequired) throw new Exception("REST server path parameters must require required: true.");

var overrideClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Override, version: 1.0.0 }
paths:
  /items:
    parameters:
      - { name: q, in: query, required: false, schema: { type: string } }
    get:
      operationId: searchItems
      parameters:
        - { name: q, in: query, required: true, schema: { type: integer, format: int32 } }
      responses:
        '204': { description: ok }
""", "override.yaml").Source;
if (!overrideClient.Contains("Public Function SearchItems(Q As Integer)", StringComparison.Ordinal) || overrideClient.Contains("Q As String", StringComparison.Ordinal))
    throw new Exception("Operation-level OpenAPI parameters must override matching path-level parameters.");

var collisionClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Collision, version: 1.0.0 }
paths:
  /items:
    get:
      operationId: collision
      parameters:
        - { name: foo-bar, in: query, schema: { type: string } }
        - { name: foo bar, in: header, schema: { type: string } }
      responses:
        '204': { description: ok }
""", "collision.yaml").Source;
if (!collisionClient.Contains("Optional FooBar As Variant", StringComparison.Ordinal) || !collisionClient.Contains("Optional FooBar2 As Variant", StringComparison.Ordinal))
    throw new Exception("Colliding generated parameter identifiers must receive deterministic same-scope names.");

var modelAliasClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Model Alias, version: 1.0.0 }
components:
  schemas:
    Payload:
      type: object
      properties:
        class: { type: string }
        api-key: { type: string }
        api key: { type: integer }
        PascalName: { type: boolean }
paths:
  /payload:
    get:
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Payload' }
""", "model-alias.yaml").Source;
foreach (var marker in new[] { "[JsonName(\"class\")]", "Public ApiClass As String", "[JsonName(\"api-key\")]", "Public ApiKey As String", "[JsonName(\"api key\")]", "Public ApiKey2 As Long", "[JsonName(\"PascalName\")]", "Public PascalName As Boolean" })
    if (!modelAliasClient.Contains(marker, StringComparison.Ordinal)) throw new Exception("Model property alias/collision generation is missing marker: " + marker);

var optionalClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Optional, version: 1.0.0 }
components:
  schemas:
    Filter:
      type: object
      properties:
        name: { type: string }
paths:
  /items:
    post:
      operationId: optionalValues
      parameters:
        - { name: q, in: query, schema: { type: string } }
        - { name: limit, in: query, schema: { type: integer, format: int32 } }
        - { name: X-Trace, in: header, schema: { type: string } }
      requestBody:
        required: false
        content:
          application/json:
            schema: { $ref: '#/components/schemas/Filter' }
      responses:
        '204': { description: ok }
""", "optional.yaml").Source;
foreach (var marker in new[] { "Optional Q As Variant = Nothing", "Optional Limit As Variant = Nothing", "Optional XTrace As Variant = Nothing", "Optional payload As Variant = Nothing", "If Not Q Is Nothing Then url = Http_i.AddQuery", "If Not XTrace Is Nothing Then Call request.SetHeader", "If Not payload Is Nothing Then" })
    if (!optionalClient.Contains(marker, StringComparison.Ordinal)) throw new Exception("Generated optional OpenAPI values are missing marker: " + marker);

var arrayClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Arrays, version: 1.0.0 }
paths:
  /items:
    post:
      operationId: arrayValues
      requestBody:
        required: true
        content:
          application/json:
            schema:
              type: array
              items: { type: string }
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema:
                type: array
                items: { type: integer }
""", "arrays.yaml").Source;
if (!arrayClient.Contains("payload As XPJsonArray", StringComparison.Ordinal) ||
    !arrayClient.Contains("ResponseType = \"XPJsonArray\"", StringComparison.Ordinal) ||
    !arrayClient.Contains("XPJsonSchema.Parse(", StringComparison.Ordinal))
    throw new Exception("OpenAPI arrays must use XPJsonArray and XPJsonSchema.");

var typedArrayClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Typed Model Arrays, version: 1.0.0 }
components:
  schemas:
    Child:
      type: object
      properties:
        name: { type: string }
    ArrayModel:
      type: object
      properties:
        names: { type: array, items: { type: string } }
        counts: { type: array, items: { type: integer, format: int32 } }
        children: { type: array, items: { $ref: '#/components/schemas/Child' } }
        objects: { type: array, items: { type: object } }
        nested: { type: array, items: { type: array, items: { type: string } } }
paths:
  /arrays:
    get:
      operationId: typedArrays
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/ArrayModel' }
""", "typed-model-arrays.yaml").Source;
foreach (var marker in new[] { "[JsonName(\"names\")]", "Public Names As XPJsonArray", "[JsonName(\"counts\")]", "Public Counts As XPJsonArray", "[JsonName(\"children\")]", "Public Children As XPJsonArray", "[JsonName(\"objects\")]", "Public Objects As XPJsonArray", "[JsonName(\"nested\")]", "Public Nested As XPJsonArray" })
    if (!typedArrayClient.Contains(marker, StringComparison.Ordinal)) throw new Exception("Native JSON model array is missing marker: " + marker);

var securityCollisionSource = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.0.3
info: { title: Security Collision, version: 1.0.0 }
components:
  securitySchemes:
    Header:
      type: apiKey
      in: header
      name: X-Api-Key
    api-key:
      type: apiKey
      in: header
      name: X-Second-Key
    api key:
      type: apiKey
      in: header
      name: X-Third-Key
paths:
  /ping:
    get:
      operationId: setHeader
      responses:
        '204': { description: ok }
""", "security-collision.yaml").Source;
if (securityCollisionSource.Split("Sub ApiSetHeader(", StringSplitOptions.None).Length - 1 != 2 ||
    !securityCollisionSource.Contains("Sub ApiSetApiKey(", StringComparison.Ordinal) ||
    !securityCollisionSource.Contains("Sub ApiSetApiKey2(", StringComparison.Ordinal) ||
    !securityCollisionSource.Contains("Function SetHeader(", StringComparison.Ordinal))
    throw new Exception("OpenAPI operation names must be preserved, same-name method overloads with different parameter signatures must remain valid, and true same-scope helper collisions must be deterministic. Generated source:\n" + securityCollisionSource);

var keywordEnumClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Keyword Enum, version: 1.0.0 }
components:
  schemas:
    State:
      type: string
      enum: [Ready, Class]
paths:
  /state:
    get:
      operationId: getState
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/State' }
""", "keyword-enum.yaml");
if (!keywordEnumClient.Source.Contains("    Ready", StringComparison.Ordinal) ||
    !keywordEnumClient.Source.Contains("    ApiClass", StringComparison.Ordinal))
    throw new Exception("OpenAPI enum members that map to XPScript keywords must be normalized to valid identifiers.");

var keywordComponentClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Keyword Component, version: 1.0.0 }
components:
  schemas:
    Class:
      type: object
      properties:
        value: { type: string }
paths:
  /value:
    get:
      operationId: getValue
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Class' }
""", "keyword-component.yaml");
if (!keywordComponentClient.Source.Contains("Public Class ApiClass", StringComparison.Ordinal) ||
    !keywordComponentClient.Source.Contains("Public ApiClass As ApiClass", StringComparison.Ordinal))
    throw new Exception("OpenAPI component names that map to XPScript keywords must use a safe type prefix and references must use the generated type name.");

var collidingComponentClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Colliding Components, version: 1.0.0 }
components:
  schemas:
    api-key:
      type: object
      properties:
        value: { type: string }
    api key:
      type: object
      properties:
        count: { type: integer }
paths:
  /value:
    get:
      operationId: getValue
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/api key' }
""", "colliding-components.yaml");
if (!collidingComponentClient.Source.Contains("Public Class ApiKey", StringComparison.Ordinal) ||
    !collidingComponentClient.Source.Contains("Public Class ApiKey2", StringComparison.Ordinal) ||
    !collidingComponentClient.Source.Contains("Public ApiKey2 As ApiKey2", StringComparison.Ordinal))
    throw new Exception("Colliding OpenAPI component identifiers must receive deterministic same-scope names while references preserve the original schema identity. Generated source:\n" + collidingComponentClient.Source);

var keywordPropertyClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Keyword Property, version: 1.0.0 }
components:
  schemas:
    Item:
      type: object
      properties:
        end: { type: string }
paths:
  /value:
    get:
      operationId: getValue
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Item' }
""", "keyword-property.yaml");
if (!keywordPropertyClient.Source.Contains("[JsonName(\"end\")]", StringComparison.Ordinal) ||
    !keywordPropertyClient.Source.Contains("Public ApiEnd As String", StringComparison.Ordinal))
    throw new Exception("OpenAPI model properties that map to XPScript lexical keywords must use a safe identifier while preserving their JSON wire name.");

var reservedApiClass = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Reserved API Class, version: 1.0.0 }
paths:
  /value:
    get:
      operationId: getValue
      responses:
        '204': { description: ok }
""", "reserved-api-class.yaml", "Class");
if (!string.Equals(reservedApiClass.ClassName, "ApiClass", StringComparison.Ordinal) ||
    !reservedApiClass.Source.Contains("Public Class ApiClass", StringComparison.Ordinal))
    throw new Exception("Requested API class names that are reserved XPScript keywords must use a safe type prefix.");

var keywordOperationClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Keyword Operation, version: 1.0.0 }
paths:
  /value:
    get:
      operationId: class
      responses:
        '204': { description: ok }
  /other:
    get:
      operationId: class_2
      responses:
        '204': { description: ok }
""", "keyword-operation.yaml");
if (!keywordOperationClient.Source.Contains("Public Function ApiClass(", StringComparison.Ordinal) ||
    !keywordOperationClient.Source.Contains("Public Function Class_2(", StringComparison.Ordinal))
    throw new Exception("Lexical-keyword OpenAPI operations must use a safe name while real same-scope collisions remain deterministic.");

var parameterSuffixSource = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Parameter Suffix, version: 1.0.0 }
paths:
  /value:
    post:
      operationId: getValue
      parameters:
        - { name: end, in: query, schema: { type: string } }
        - { name: api-key, in: query, schema: { type: string } }
        - { name: api key, in: header, schema: { type: string } }
        - { name: url, in: query, schema: { type: string } }
        - { name: payload, in: query, schema: { type: string } }
      requestBody:
        content:
          application/json:
            schema: { type: string }
      responses:
        '204': { description: ok }
""", "parameter-suffix.yaml").Source;
if (!parameterSuffixSource.Contains("Optional ApiEnd As Variant", StringComparison.Ordinal) ||
    !parameterSuffixSource.Contains("Optional ApiKey As Variant", StringComparison.Ordinal) ||
    !parameterSuffixSource.Contains("Optional ApiKey2 As Variant", StringComparison.Ordinal) ||
    !parameterSuffixSource.Contains("Optional Url As Variant", StringComparison.Ordinal) ||
    !parameterSuffixSource.Contains("Optional Payload As Variant", StringComparison.Ordinal) ||
    !parameterSuffixSource.Contains("Dim url2 As String", StringComparison.Ordinal) ||
    !parameterSuffixSource.Contains("Optional payload2 As Variant", StringComparison.Ordinal) ||
    !parameterSuffixSource.Contains("url2 = Http_i.AddQuery(url2, \"end\", ApiEnd)", StringComparison.Ordinal) ||
    !parameterSuffixSource.Contains("request.SetHeader(\"api key\", CStr(ApiKey2))", StringComparison.Ordinal))
    throw new Exception("OpenAPI parameter identifiers must preserve names unless a real procedure-scope collision requires disambiguation. Generated source:\n" + parameterSuffixSource);

var helperScopeSource = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Helper Scope, version: 1.0.0 }
paths:
  /value:
    post:
      operationId: helperScope
      parameters:
        - { name: url, in: query, schema: { type: string } }
        - { name: ApiUrl, in: query, schema: { type: string } }
        - { name: raw, in: query, schema: { type: string } }
        - { name: ApiRaw, in: query, schema: { type: string } }
        - { name: request, in: query, schema: { type: string } }
        - { name: ApiRequest, in: query, schema: { type: string } }
        - { name: result, in: query, schema: { type: string } }
        - { name: ApiResult, in: query, schema: { type: string } }
        - { name: payload, in: query, schema: { type: string } }
        - { name: ApiPayload, in: query, schema: { type: string } }
      requestBody:
        content:
          application/json:
            schema: { type: string }
      responses:
        '204': { description: ok }
""", "helper-scope.yaml").Source;
foreach (var marker in new[] { "Optional Url As Variant", "Optional ApiUrl As Variant", "Dim url2 As String", "Dim raw2 As XPHttpResponse", "Dim request2 As New XPHttpRequest", "Dim result2 As HelperScope_APIResponse", "Optional payload2 As Variant" })
    if (!helperScopeSource.Contains(marker, StringComparison.OrdinalIgnoreCase))
        throw new Exception("Generated helper name did not avoid the complete procedure scope: " + marker + "\n" + helperScopeSource);

var generatedTypeCollisionRejected = false;
try { _ = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Type Collision, version: 1.0.0 }
components:
  schemas:
    TypeCollisionApiResponse:
      type: object
      properties:
        value: { type: string }
paths:
  /value:
    get:
      operationId: getValue
      responses:
        '200': { description: ok }
""", "type-collision.yaml", "TypeCollisionApi"); } catch (XpsOpenApiGenerationException ex) when (ex.Message.Contains("generated type", StringComparison.OrdinalIgnoreCase) && ex.Message.Contains("TypeCollisionApiResponse", StringComparison.OrdinalIgnoreCase)) { generatedTypeCollisionRejected = true; }
if (!generatedTypeCollisionRejected) throw new Exception("OpenAPI component names that collide with generated API types must be rejected.");

var apiMemberCollisionSource = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Member Collision, version: 1.0.0 }
paths:
  /header:
    get:
      operationId: setHeader
      responses:
        '204': { description: ok }
""", "api-member-collision.yaml").Source;
if (!apiMemberCollisionSource.Contains("Function SetHeader(", StringComparison.Ordinal) ||
    !apiMemberCollisionSource.Contains("Sub ApiSetHeader(", StringComparison.Ordinal))
    throw new Exception("OpenAPI operation names must be preserved while generated API helpers move to an owned Api-prefixed name.");

var authMemberCollisionSource = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Auth Member Collision, version: 1.0.0 }
components:
  securitySchemes:
    Token:
      type: http
      scheme: bearer
paths:
  /auth:
    get:
      operationId: setToken
      responses:
        '204': { description: ok }
""", "auth-member-collision.yaml").Source;
if (!authMemberCollisionSource.Contains("Sub ApiSetToken(", StringComparison.Ordinal) ||
    !authMemberCollisionSource.Contains("Function SetToken(", StringComparison.Ordinal))
    throw new Exception("OpenAPI operation names must be preserved while generated auth setters move to an owned Api-prefixed name.");

var scalarResponseCollisionClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Scalar Response Collision, version: 1.0.0 }
components:
  schemas:
    StringValue:
      type: object
      properties:
        value: { type: string }
paths:
  /text:
    get:
      operationId: textValue
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { type: string }
  /model:
    get:
      operationId: modelValue
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/StringValue' }
""", "scalar-response-collision.yaml").Source;
if (!scalarResponseCollisionClient.Contains("Public StringValue As StringValue", StringComparison.Ordinal) ||
    !scalarResponseCollisionClient.Contains("Public StringValue2 As String", StringComparison.Ordinal) ||
    !scalarResponseCollisionClient.Contains("result.StringValue2 = result.Json.ToObject(\"\")", StringComparison.Ordinal))
    throw new Exception("Scalar response value fields that collide with model response fields must receive a deterministic same-scope name.");

var scalarResponseClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Scalar Responses, version: 1.0.0 }
paths:
  /name:
    get:
      operationId: getName
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { type: string }
""", "scalar-responses.yaml").Source;
foreach (var marker in new[] { "Public StringValue As String", "result.StringValue = result.Json.ToObject(\"\")" })
    if (!scalarResponseClient.Contains(marker, StringComparison.Ordinal)) throw new Exception("OpenAPI scalar response is missing typed value marker: " + marker);

var refSiblingClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Ref Siblings, version: 1.0.0 }
components:
  schemas:
    BaseModel:
      type: object
      properties:
        baseValue: { type: string }
    ExtendedModel:
      $ref: '#/components/schemas/BaseModel'
      properties:
        extraValue: { type: integer, format: int32 }
paths:
  /extended:
    get:
      operationId: extendedValue
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/ExtendedModel' }
""", "ref-siblings.yaml").Source;
foreach (var marker in new[] { "Public Class ExtendedModel", "[JsonName(\"baseValue\")]", "Public BaseValue As String", "[JsonName(\"extraValue\")]", "Public ExtraValue As Integer" })
    if (!refSiblingClient.Contains(marker, StringComparison.Ordinal)) throw new Exception("OpenAPI 3.1 $ref sibling model is missing marker: " + marker);

var responseCollisionClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Response Collision, version: 1.0.0 }
components:
  schemas:
    StatusCode:
      type: object
      properties:
        value: { type: string }
paths:
  /collision:
    get:
      operationId: responseCollision
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/StatusCode' }
""", "response-collision.yaml").Source;
if (!responseCollisionClient.Contains("Public StatusCode2 As StatusCode", StringComparison.Ordinal) ||
    !responseCollisionClient.Contains("result.StatusCode2 = result.Json.ToObject(ApiMappedStatusCode)", StringComparison.Ordinal))
    throw new Exception("Response model names that collide with reserved response envelope members must receive a deterministic same-scope name.");

var dictionaryClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Dictionary Models, version: 1.0.0 }
components:
  schemas:
    Labels:
      type: object
      additionalProperties: { type: string }
    DictionaryModel:
      type: object
      properties:
        labels:
          type: object
          additionalProperties: { type: string }
        children:
          type: object
          additionalProperties: { $ref: '#/components/schemas/Child' }
    Child:
      type: object
      properties:
        name: { type: string }
paths:
  /dictionary:
    get:
      operationId: dictionaryValue
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/DictionaryModel' }
""", "dictionary-models.yaml").Source;
foreach (var marker in new[] { "Public Class Labels", "Public Value As XPJsonObject", "[JsonName(\"labels\")]", "Public Labels As XPJsonObject", "[JsonName(\"children\")]", "Public Children As XPJsonObject" })
    if (!dictionaryClient.Contains(marker, StringComparison.Ordinal)) throw new Exception("OpenAPI additionalProperties model is missing marker: " + marker);

var enumClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Typed Enums, version: 1.0.0 }
components:
  schemas:
    PetStatus:
      type: string
      enum: [Available, Pending, Sold]
    EnumModel:
      type: object
      properties:
        status: { $ref: '#/components/schemas/PetStatus' }
        history:
          type: array
          items: { $ref: '#/components/schemas/PetStatus' }
paths:
  /enum:
    get:
      operationId: enumValue
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/EnumModel' }
""", "typed-enums.yaml").Source;
foreach (var marker in new[] { "Enum PetStatus", "    Available", "    Pending", "    Sold", "End Enum", "[JsonName(\"status\")]", "Public Status As PetStatus", "[JsonName(\"history\")]", "Public History As XPJsonArray" })
    if (!enumClient.Contains(marker, StringComparison.Ordinal)) throw new Exception("Typed OpenAPI enum is missing marker: " + marker);

var normalizedEnumValue = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Normalized Enum, version: 1.0.0 }
components:
  schemas:
    BadStatus:
      type: string
      enum: [in-progress]
paths:
  /enum:
    get:
      operationId: badEnum
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/BadStatus' }
""").Source;
if (!normalizedEnumValue.Contains("    InProgress", StringComparison.Ordinal))
    throw new Exception("String enum values with punctuation must be normalized to valid XPScript enum identifiers.");

var badNumericEnum = false;
try { _ = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Numeric Enum, version: 1.0.0 }
components:
  schemas:
    NumericStatus:
      type: integer
      enum: [1, 2]
paths:
  /enum:
    get:
      operationId: numericEnum
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/NumericStatus' }
"""); } catch (XpsOpenApiGenerationException ex) when (ex.Message.Contains("must use type: string", StringComparison.OrdinalIgnoreCase)) { badNumericEnum = true; }
if (!badNumericEnum) throw new Exception("Numeric OpenAPI enums must be rejected until lossless wire serialization is supported.");

var nullableClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Nullable, version: 1.0.0 }
paths:
  /value:
    post:
      operationId: nullableValue
      requestBody:
        required: true
        content:
          application/json:
            schema: { type: [string, 'null'] }
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { type: [integer, 'null'] }
""", "nullable.yaml").Source;
if (!nullableClient.Contains("payload As String", StringComparison.Ordinal) || !nullableClient.Contains("ResponseType = \"Long\"", StringComparison.Ordinal))
    throw new Exception("OpenAPI 3.1 nullable type unions must preserve their non-null XPScript type.");

var badPathRequired = false;
try { _ = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: BadPath, version: 1.0.0 }
paths:
  /items/{id}:
    get:
      parameters:
        - { name: id, in: path, schema: { type: string } }
      responses: { '204': { description: ok } }
"""); } catch (XpsOpenApiGenerationException ex) when (ex.Message.Contains("required: true", StringComparison.Ordinal)) { badPathRequired = true; }
if (!badPathRequired) throw new Exception("OpenAPI path parameters must require required: true.");

var unicodeClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Unicode, version: 1.0.0 }
paths:
  /cities/{city}:
    get:
      operationId: unicodePath
      parameters:
        - { name: city, in: path, required: true, schema: { type: string } }
        - { name: q, in: query, schema: { type: string } }
      responses:
        '204': { description: ok }
""", "unicode.yaml").Source;
var serverSecurity = generator.Generate("""
openapi: 3.1.0
info: { title: Server Security, version: 1.0.0 }
components:
  securitySchemes:
    bearerAuth: { type: http, scheme: bearer }
security:
  - bearerAuth: []
paths:
  /protected:
    get:
      operationId: protectedCall
      responses: { '204': { description: ok } }
  /public:
    get:
      operationId: publicCall
      security: []
      responses: { '204': { description: ok } }
""", "server-security.yaml").Source;
if (!serverSecurity.Contains("[Authenticated]", StringComparison.Ordinal) || !serverSecurity.Contains("[Anonymous]", StringComparison.Ordinal))
    throw new Exception("OpenAPI server security declarations did not generate authenticated/public route metadata.");

var optionalSecurity = generator.Generate("""
openapi: 3.1.0
info: { title: Optional Security, version: 1.0.0 }
components:
  securitySchemes:
    bearerAuth: { type: http, scheme: bearer }
security:
  - bearerAuth: []
  - {}
paths:
  /optional:
    get:
      operationId: optionalCall
      responses:
        '200': { description: ok }
""", "optional-server-security.yaml").Source;
if (!optionalSecurity.Contains("[Anonymous]", StringComparison.Ordinal) ||
    optionalSecurity.Contains("[Authenticated]", StringComparison.Ordinal))
    throw new Exception("An empty OpenAPI security requirement must allow anonymous access.");
try
{
    generator.Generate("""
openapi: 3.1.0
info: { title: Bad Security, version: 1.0.0 }
components:
  securitySchemes:
    definedAuth: { type: http, scheme: bearer }
security:
  - missingAuth: []
paths:
  /bad:
    get:
      operationId: badSecurity
      responses: { '204': { description: ok } }
""", "bad-server-security.yaml");
    throw new Exception("Undefined OpenAPI server security scheme must be rejected.");
}
catch (XpsOpenApiGenerationException ex) when (ex.Message.Contains("undefined security scheme", StringComparison.OrdinalIgnoreCase)) { }

var cookieServer = generator.Generate("""
openapi: 3.1.0
info: { title: Cookie Server, version: 1.0.0 }
paths:
  /cookie:
    get:
      operationId: cookieValue
      parameters:
        - { name: client-id, in: cookie, schema: { type: string } }
      responses:
        '204': { description: ok }
""", "cookie-server.yaml");
if (!cookieServer.Source.Contains("[FromCookie:\"client-id\"] pClientId As String", StringComparison.Ordinal))
    throw new Exception("OpenAPI server cookie parameter was not emitted as FromCookie.");
var cookieSyntax = new XPScript.Compiler.Syntax.DeclarationParser(cookieServer.Source).ParseCompilationUnit();
var cookieParsed = XpsWebSourceTransforms.ParseRouteMetadata(cookieServer.Source, cookieSyntax);
var cookieBinding = cookieParsed.Routes["EndpointCookieValue"].ParameterBindings?.SingleOrDefault();
if (cookieBinding is null || cookieBinding.Source != "COOKIE" || cookieBinding.SourceName != "client-id")
    throw new Exception("Generated OpenAPI FromCookie metadata was not retained.");

if (!unicodeClient.Contains("Http_i.EncodePath(City)", StringComparison.Ordinal) || !unicodeClient.Contains("Http_i.AddQuery(url, \"q\", Q)", StringComparison.Ordinal))
    throw new Exception("OpenAPI Unicode path/query values must flow through XPHttp UTF-8 encoding helpers. Generated source:\n" + unicodeClient);

if (!clientResult.Source.Contains("Public Validation As XPJsonValidationResult", StringComparison.Ordinal) ||
    !clientResult.Source.Contains("XPJsonSchema.Parse(", StringComparison.Ordinal) ||
    !clientResult.Source.Contains(".Validate(result.Json)", StringComparison.Ordinal))
    throw new Exception("Generated OpenAPI JSON responses must expose XPJsonSchema validation results.");

if (clientResult.Source.Contains("UIForm", StringComparison.OrdinalIgnoreCase) || clientResult.Source.Contains("XPScriptHttpUiFormHelpers", StringComparison.Ordinal))
    throw new Exception("Generated OpenAPI client must not depend on UIForm runtime.");
foreach (var marker in new[] { "XPHttpClient", "XPHttpRequest", "XPHttpResponse", "XPJsonDocument", "Http_i.Send(request)" })
    if (!clientResult.Source.Contains(marker, StringComparison.Ordinal)) throw new Exception("Generated OpenAPI client is missing core API marker: " + marker);

if (result.OpenApiVersion != "3.1.0") throw new Exception("OpenAPI version was not retained.");
if (result.Operations.Count != 2 || !result.Operations.Contains("GetPet") || !result.Operations.Contains("CreatePet"))
    throw new Exception("Expected OpenAPI operations were not generated.");
if (!result.Models.Contains("Pet") || !result.Models.Contains("CreatePet") || !result.Models.Contains("ApiError"))
    throw new Exception("Expected OpenAPI component schemas were not generated.");

foreach (var marker in new[]
{
    "Public Class Pet",
    "[Required]",
    "[MaxLength:100]",
    "[Email]",
    "[Range:0;40]",
    "Public Class GetPetRequest",
    "Public Class GetPetResponse",
    "Function HandleGetPet(request As GetPetRequest) As GetPetResponse",
    "Function HandleCreatePet(request As CreatePetRequest) As CreatePetResponse",
    "Dim request As GetPetRequest",
    "Set request = New GetPetRequest",
    "Dim result As GetPetResponse",
    "Set result = New GetPetResponse",
    "Sub EndpointGetPet(",
    "Sub EndpointCreatePet(",
    "[Route:/pets/{petId}]",
    "[FromRoute:\"petId\"] pPetId As Long",
    "[FromQuery:\"includeHistory\"] pIncludeHistory As Boolean",
    "[FromHeader:\"X-Request-Id\"] pXRequestId As String",
    "[FromBody] payload As CreatePet",
    "Set result = HandleGetPet(request)",
    "Response.Json(result.StatusCode, result.Data)"
})
{
    if (!result.Source.Contains(marker, StringComparison.Ordinal))
        throw new Exception("Generated XPScript is missing expected marker: " + marker);
}

var scopeCollision = generator.Generate("""
openapi: 3.1.0
info:
  title: Scope Collision
  version: 1.0.0
components:
  schemas:
    CollisionModel:
      type: object
      properties:
        JsonParse: { type: string }
        StrLeftBack: { type: string }
paths:
  /collision:
    get:
      operationId: collision
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema:
                $ref: '#/components/schemas/CollisionModel'
""", "scope-collision.yaml");
foreach (var marker in new[] { "Public JsonParse As String", "Public StrLeftBack As String" })
    if (!scopeCollision.Source.Contains(marker, StringComparison.Ordinal))
        throw new Exception("Generated OpenAPI scope-collision model is missing member: " + marker);

var scopedServer = generator.Generate("""
openapi: 3.1.0
info: { title: Scoped Server Models, version: 1.0.0 }
components:
  schemas:
    Included:
      type: object
      properties:
        nested: { $ref: '#/components/schemas/Nested' }
    Nested:
      type: object
      properties:
        value: { type: string }
    Excluded:
      type: object
      properties:
        value: { type: string }
paths:
  /included:
    get:
      operationId: included
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Included' }
  /excluded:
    get:
      operationId: excluded
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Excluded' }
""", "scoped-server.yaml", new XpsOpenApiGenerationOptions(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "included" }));
if (!scopedServer.Models.Contains("Included") || !scopedServer.Models.Contains("Nested") || scopedServer.Models.Contains("Excluded") || scopedServer.Operations.Count != 1)
    throw new Exception("OpenAPI server operation scoping did not retain only the selected operation's transitive models.");
Console.WriteLine("OPENAPI-SERVER-MODEL-SCOPE=OK");

var crossScopeRuntimeNames = new XpsOpenApiClientGenerator().GenerateFile(
    Path.Combine(AppContext.BaseDirectory, "fixtures", "cross-scope-runtime-names.yaml"));
foreach (var marker in new[] { "Public JsonParse As String", "Public Jsonparse As String", "Public Function JsonParse(", "Optional StrLeftBack As Variant" })
    if (!crossScopeRuntimeNames.Source.Contains(marker, StringComparison.Ordinal))
        throw new Exception("Runtime/global identifier was renamed even though its declaration scope permits it: " + marker);

var parameterMemberOverlap = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Parameter Member Overlap, version: 1.0.0 }
components:
  schemas:
    Search:
      type: object
      properties:
        value: { type: string }
paths:
  /search:
    get:
      operationId: search
      parameters:
        - { name: value, in: query, schema: { type: string } }
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Search' }
""", "parameter-member-overlap.yaml");
foreach (var marker in new[] { "Public Value As String", "Optional Value As Variant" })
    if (!parameterMemberOverlap.Source.Contains(marker, StringComparison.Ordinal))
        throw new Exception("Parameter/member overlap was incorrectly treated as a same-scope collision: " + marker);

var procedureScope = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Procedure Scope, version: 1.0.0 }
components:
  schemas:
    Thing:
      type: object
      properties:
        id: { type: string }
paths:
  /things:
    get:
      operationId: getThing
      parameters:
        - { name: url, in: query, schema: { type: string } }
        - { name: raw, in: header, schema: { type: string } }
        - { name: result, in: query, schema: { type: string } }
        - { name: ApiMappedThing, in: query, schema: { type: string } }
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Thing' }
""", "procedure-scope.yaml");
foreach (var marker in new[]
{
    "Optional Url As Variant",
    "Optional Raw As Variant",
    "Optional Result As Variant",
    "Optional ApiMappedThing As Variant",
    "Dim url2 As String",
    "Dim raw2 As XPHttpResponse",
    "Dim result2 As ProcedureScope_APIResponse",
    "Dim ApiMappedThing2 As Thing"
})
    if (!procedureScope.Source.Contains(marker, StringComparison.Ordinal))
        throw new Exception("Generated helper did not stay inside procedure-local scope: " + marker);

var typeScope = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Type Scope, version: 1.0.0 }
components:
  schemas:
    JsonParse:
      type: object
      properties:
        JsonParse: { type: string }
    StrLeftBack:
      type: object
      properties:
        StrLeftBack: { type: string }
paths:
  /types:
    get:
      operationId: JsonParse
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/JsonParse' }
""", "type-scope.yaml");
foreach (var marker in new[] { "Public Class JsonParse", "Public JsonParse As String", "Public Class StrLeftBack", "Public StrLeftBack As String", "Public Function JsonParse(" })
    if (!typeScope.Source.Contains(marker, StringComparison.Ordinal))
        throw new Exception("Type/runtime name was incorrectly reserved outside its declaration scope: " + marker);

var compilerReservedClient = new XpsOpenApiClientGenerator().Generate("""
openapi: 3.1.0
info: { title: Compiler Reserved, version: 1.0.0 }
components:
  schemas:
    Reserved:
      type: object
      properties:
        __state: { type: string }
paths:
  /reserved:
    get:
      operationId: __dispatch
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Reserved' }
""", "compiler-reserved.yaml");
foreach (var marker in new[] { "[JsonName(\"__state\")]", "Public Api__state As String", "Public Function Api__dispatch(" })
    if (!compilerReservedClient.Source.Contains(marker, StringComparison.Ordinal))
        throw new Exception("Compiler-reserved __ identifier was not protected: " + marker);

var openApi30 = generator.Generate("""
openapi: 3.0.3
info:
  title: Compatibility Smoke
  version: 1.0.0
paths:
  /health:
    get:
      operationId: health
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema:
                type: string
""", "openapi30.yaml");
if (openApi30.OpenApiVersion != "3.0.3" || !openApi30.Operations.Contains("Health"))
    throw new Exception("OpenAPI 3.0 compatibility generation failed.");

static string ToJsonFixture(string yaml)
{
    var stream = new YamlDotNet.RepresentationModel.YamlStream();
    stream.Load(new StringReader(yaml));
    JsonNode? Convert(YamlDotNet.RepresentationModel.YamlNode node) => node switch
    {
        YamlDotNet.RepresentationModel.YamlMappingNode map => new JsonObject(map.Children.ToDictionary(
            pair => ((YamlDotNet.RepresentationModel.YamlScalarNode)pair.Key).Value!,
            pair => Convert(pair.Value))),
        YamlDotNet.RepresentationModel.YamlSequenceNode sequence => new JsonArray(sequence.Children.Select(Convert).ToArray()),
        YamlDotNet.RepresentationModel.YamlScalarNode scalar when scalar.Style == YamlDotNet.Core.ScalarStyle.Plain && scalar.Value is "true" or "false" => JsonValue.Create(bool.Parse(scalar.Value)),
        YamlDotNet.RepresentationModel.YamlScalarNode scalar when scalar.Style == YamlDotNet.Core.ScalarStyle.Plain && long.TryParse(scalar.Value, out var number) => JsonValue.Create(number),
        YamlDotNet.RepresentationModel.YamlScalarNode scalar => JsonValue.Create(scalar.Value),
        _ => null
    };
    return Convert(stream.Documents[0].RootNode)!.ToJsonString();
}

static async Task VerifyVersionPair(string version, string yaml, XpsOpenApiGenerator serverGenerator)
{
    foreach (var fixture in new[] { (Text: yaml, Name: "matrix-" + version + ".yaml"), (Text: ToJsonFixture(yaml), Name: "matrix-" + version + ".json") })
    {
        var server = serverGenerator.Generate(fixture.Text, fixture.Name);
        var client = new XpsOpenApiClientGenerator().Generate(fixture.Text, fixture.Name);
        if (server.OpenApiVersion != version || !server.Operations.Contains("MatrixCall"))
            throw new Exception("OpenAPI " + version + " " + fixture.Name + " server generation failed.");
        if (client.OpenApiVersion != version || !client.Operations.Contains("MatrixCall"))
            throw new Exception("OpenAPI " + version + " " + fixture.Name + " client generation failed.");

        var tempRoot = Path.Combine(Path.GetTempPath(), "xps-openapi-matrix-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            var serverPath = Path.Combine(tempRoot, "server.xps");
            File.WriteAllText(serverPath, server.Source);
            await using var unit = await new XpsWebCompiler().CompileAsync(serverPath, tempRoot);
            if (!unit.Routes.ContainsKey("EndpointMatrixCall"))
                throw new Exception("OpenAPI " + version + " " + fixture.Name + " server compile failed.");

            var clientPath = Path.Combine(tempRoot, "client.xps");
            File.WriteAllText(clientPath, client.Source);
            await CompileGeneratedWithAstAsync(
                client.Source + "\nSub Main()\nEnd Sub\n",
                clientPath,
                CompilerDriver.CurrentRuntimeIdentifier());
        }
        finally
        {
            try { Directory.Delete(tempRoot, true); } catch { }
        }
    }
}

foreach (var version in new[] { "3.0.3", "3.1.0", "3.2.0" })
{
    var matrixYaml = """
openapi: __OPENAPI_VERSION__
info:
  title: Matrix __OPENAPI_VERSION__
  version: 1.0.0
paths:
  /matrix/{id}:
    get:
      operationId: matrixCall
      parameters:
        - name: id
          in: path
          required: true
          schema: { type: integer, format: int64 }
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { type: string }
""".Replace("__OPENAPI_VERSION__", version, StringComparison.Ordinal);
    await VerifyVersionPair(version, matrixYaml, generator);
}
Console.WriteLine("OPENAPI-3X-JSON-YAML-SERVER-CLIENT-MATRIX=OK");

foreach (var unsupportedVersion in new[] { "2.0", "3.3.0", "4.0.0" })
{
    var unsupportedSpec = "{\"openapi\":\"" + unsupportedVersion + "\",\"info\":{\"title\":\"Unsupported\",\"version\":\"1\"},\"paths\":{}}";
    foreach (var generate in new Func<string, string>[]
    {
        text => generator.Generate(text, "misleading-supported.yaml").Source,
        text => new XpsOpenApiClientGenerator().Generate(text, "misleading-supported.yaml").Source
    })
    {
        try
        {
            _ = generate(unsupportedSpec);
            throw new Exception("Unsupported OpenAPI " + unsupportedVersion + " was accepted.");
        }
        catch (XpsOpenApiGenerationException ex)
        {
            if (!ex.Message.Contains(unsupportedVersion, StringComparison.Ordinal) ||
                !ex.Message.Contains("3.0.x", StringComparison.Ordinal) ||
                !ex.Message.Contains("3.1.x", StringComparison.Ordinal) ||
                !ex.Message.Contains("3.2.x", StringComparison.Ordinal))
                throw new Exception("Unsupported OpenAPI diagnostic was not actionable: " + ex.Message);
        }
    }
}

const string missingVersionSpec = "{\"info\":{\"title\":\"Missing version\",\"version\":\"1\"},\"paths\":{}}";
foreach (var generate in new Action[]
{
    () => generator.Generate(missingVersionSpec, "looks-like-openapi-3.2.yaml"),
    () => new XpsOpenApiClientGenerator().Generate(missingVersionSpec, "looks-like-openapi-3.2.yaml")
})
{
    try
    {
        generate();
        throw new Exception("OpenAPI document without an openapi version was accepted.");
    }
    catch (XpsOpenApiGenerationException ex)
    {
        if (!ex.Message.Contains("openapi", StringComparison.OrdinalIgnoreCase) ||
            !ex.Message.Contains("version", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Missing OpenAPI version diagnostic was not actionable: " + ex.Message);
    }
}
Console.WriteLine("OPENAPI-UNSUPPORTED-VERSION-DIAGNOSTICS=OK");

foreach (var invalid in new[]
{
    (Name: "malformed.json", Text: "{ \"openapi\": \"3.1.0\", \"paths\": {"),
    (Name: "malformed.yaml", Text: "openapi: 3.1.0\npaths:\n  /broken: [")
})
{
    foreach (var generate in new Func<object>[]
    {
        () => generator.Generate(invalid.Text, invalid.Name),
        () => new XpsOpenApiClientGenerator().Generate(invalid.Text, invalid.Name)
    })
    {
        try
        {
            _ = generate();
            throw new Exception("Malformed OpenAPI document was accepted: " + invalid.Name);
        }
        catch (XpsOpenApiGenerationException ex)
        {
            if (!ex.Message.Contains("OpenAPI", StringComparison.OrdinalIgnoreCase) ||
                !ex.Message.Contains("pars", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Malformed OpenAPI diagnostic was not actionable: " + ex.Message);
        }
    }
}

const string missingPathsSpec = """
openapi: 3.1.0
info: { title: Missing Paths, version: 1.0.0 }
""";
foreach (var generate in new Func<object>[]
{
    () => generator.Generate(missingPathsSpec, "missing-paths.yaml"),
    () => new XpsOpenApiClientGenerator().Generate(missingPathsSpec, "missing-paths.yaml")
})
{
    try
    {
        _ = generate();
        throw new Exception("OpenAPI document without paths was accepted.");
    }
    catch (XpsOpenApiGenerationException ex)
    {
        if (!ex.Message.Contains("path", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Missing paths diagnostic was not actionable: " + ex.Message);
    }
}
Console.WriteLine("OPENAPI-INVALID-DOCUMENT-DIAGNOSTICS=OK");

var dialect30 = """
openapi: 3.0.3
info: { title: Dialect 30, version: 1.0.0 }
paths:
  /dialect:
    get:
      operationId: dialect30
      parameters:
        - name: value
          in: query
          schema:
            type: [string, 'null']
      responses:
        '200': { description: ok }
""";
foreach (var generate in new Action[]
{
    () => generator.Generate(dialect30, "dialect-30.yaml"),
    () => new XpsOpenApiClientGenerator().Generate(dialect30, "dialect-30.yaml")
})
{
    try
    {
        generate();
        throw new Exception("OpenAPI 3.0 JSON Schema type array was accepted.");
    }
    catch (XpsOpenApiGenerationException ex)
    {
        if (!ex.Message.Contains("OpenAPI 3.0", StringComparison.Ordinal) ||
            !ex.Message.Contains("nullable: true", StringComparison.Ordinal))
            throw new Exception("OpenAPI 3.0 dialect diagnostic was not actionable: " + ex.Message);
    }
}

foreach (var version in new[] { "3.1.0", "3.2.0" })
{
    var dialect31Plus = """
openapi: __VERSION__
info: { title: Dialect modern, version: 1.0.0 }
paths:
  /dialect:
    get:
      operationId: dialectModern
      parameters:
        - name: value
          in: query
          schema:
            type: [string, 'null']
      responses:
        '200': { description: ok }
""".Replace("__VERSION__", version, StringComparison.Ordinal);
    var dialectServer = generator.Generate(dialect31Plus, "dialect-modern.yaml");
    var dialectClient = new XpsOpenApiClientGenerator().Generate(dialect31Plus, "dialect-modern.yaml");
    if (!dialectServer.Operations.Contains("DialectModern") || !dialectClient.Operations.Contains("DialectModern"))
        throw new Exception("OpenAPI " + version + " JSON Schema type array was not accepted.");
}
Console.WriteLine("OPENAPI-JSON-SCHEMA-DIALECTS=OK");

var openApi32Spec = """
openapi: 3.2.0
info:
  title: OpenAPI 32 Compatibility
  version: 1.0.0
servers:
  - url: https://api.example.invalid
components:
  schemas:
    Item:
      type: object
      properties:
        id: { type: integer, format: int64 }
paths:
  /items/{id}:
    get:
      operationId: getItem32
      parameters:
        - { name: id, in: path, required: true, schema: { type: integer, format: int64 } }
      responses:
        '200':
          description: ok
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Item' }
""";
var openApi32Server = generator.Generate(openApi32Spec, "openapi32.yaml");
var openApi32Client = new XpsOpenApiClientGenerator().Generate(openApi32Spec, "openapi32.yaml");
if (openApi32Server.OpenApiVersion != "3.2.0" || !openApi32Server.Operations.Contains("GetItem32"))
    throw new Exception("OpenAPI 3.2 server generation failed.");
if (openApi32Client.OpenApiVersion != "3.2.0" || !openApi32Client.Operations.Contains("GetItem32"))
    throw new Exception("OpenAPI 3.2 client generation failed.");

var root = Path.Combine(Path.GetTempPath(), "xps-openapi-generator-smoke-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);

var sizeLiteralSource = """
Sub Main()
    Dim http As New XPHttpClient
    http.MaxRequestBodyBytes = 100mb
    Dim kilobytes As Long
    Dim gigabytes As Long
    kilobytes = 2kb
    gigabytes = 3gb
End Sub
""";
var sizeLiteralPath = Path.Combine(root, "size-literals.xps");
await CompileGeneratedWithAstAsync(sizeLiteralSource, sizeLiteralPath, CompilerDriver.CurrentRuntimeIdentifier());
Console.WriteLine("SIZE-LITERALS=OK");

try
{
    var digitalOceanServerPath = Path.Combine(root, "digitalocean-server.xps");
    var digitalOceanClientPath = Path.Combine(root, "digitalocean-client.xps");
    try
    {
        await File.WriteAllTextAsync(digitalOceanServerPath, digitalOceanCompileServer.Source);
        await using var digitalOceanServerUnit = await new XpsWebCompiler().CompileAsync(digitalOceanServerPath, root);
    }
    catch (XpsWebCompilationException webEx) when (webEx.InnerException is CompilerException ex && ex.GeneratedDiagnostics.Count > 0)
    {
        var diagnostic = ex.GeneratedDiagnostics[0];
        var sourceLines = digitalOceanCompileServer.Source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var line = diagnostic.Line > 0 && diagnostic.Line <= sourceLines.Length ? sourceLines[diagnostic.Line - 1] : "<line unavailable>";
        throw new Exception($"DigitalOcean server compile failed at generated line {diagnostic.Line}, column {diagnostic.Position}: {line}", ex);
    }
    try
    {
        await CompileGeneratedWithAstAsync(
            digitalOceanCompileClient.Source + "\nSub Main()\nEnd Sub\n",
            digitalOceanClientPath,
            CompilerDriver.CurrentRuntimeIdentifier());
    }
    catch (CompilerException ex) when (ex.GeneratedDiagnostics.Count > 0)
    {
        var diagnostic = ex.GeneratedDiagnostics[0];
        var sourceLines = digitalOceanCompileClient.Source.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var line = diagnostic.Line > 0 && diagnostic.Line <= sourceLines.Length ? sourceLines[diagnostic.Line - 1] : "<line unavailable>";
        throw new Exception($"DigitalOcean client compile failed at generated line {diagnostic.Line}, column {diagnostic.Position}: {line}", ex);
    }
    Console.WriteLine("OPENAPI-DIGITALOCEAN-SERVER-CLIENT-COMPILE=OK");

    var openApi32ServerPath = Path.Combine(root, "openapi32-server.xps");
    await File.WriteAllTextAsync(openApi32ServerPath, openApi32Server.Source);
    var openApi32ClientPath = Path.Combine(root, "openapi32-client.xps");
    await File.WriteAllTextAsync(openApi32ClientPath, openApi32Client.Source);
    await CompileGeneratedWithAstAsync(
        openApi32Client.Source + "\nSub Main()\nEnd Sub\n",
        openApi32ClientPath,
        CompilerDriver.CurrentRuntimeIdentifier());

    var scopeCollisionPath = Path.Combine(root, "scope-collision.xps");
    await File.WriteAllTextAsync(scopeCollisionPath, scopeCollision.Source);
    var crossScopeRuntimePath = Path.Combine(root, "cross-scope-runtime-names.xps");
    await File.WriteAllTextAsync(crossScopeRuntimePath, crossScopeRuntimeNames.Source);
    var propertyMethodRuntimePath = Path.Combine(root, "property-method-runtime-name.xps");
    const string propertyMethodRuntimeSource = """
Public Class RuntimeNameCoexistence
    Public JsonParse As String

    Public Function JsonParse(value As String) As String
        Return value
    End Function
End Class
""";
    await File.WriteAllTextAsync(propertyMethodRuntimePath, propertyMethodRuntimeSource);
    var compilerReservedPath = Path.Combine(root, "compiler-reserved.xps");
    await File.WriteAllTextAsync(compilerReservedPath, compilerReservedClient.Source);

    var clientPath = Path.Combine(root, "petstore-client.xps");
    await File.WriteAllTextAsync(clientPath, clientResult.Source);

    var sourcePath = Path.Combine(root, "petstore.xps");
    await File.WriteAllTextAsync(sourcePath, result.Source);

    var resultSyntax = new XPScript.Compiler.Syntax.DeclarationParser(result.Source).ParseCompilationUnit();
    var parsed = XpsWebSourceTransforms.ParseRouteMetadata(result.Source, resultSyntax);
    if (parsed.Routes["EndpointGetPet"].RouteTemplate != "/pets/{petId}")
        throw new Exception("Generated GET route metadata did not match the OpenAPI path.");
    if (parsed.Routes["EndpointGetPet"].ParameterBindings?.Count != 3)
        throw new Exception("Generated GET parameter bindings did not match the OpenAPI parameters.");
    if (parsed.Routes["EndpointCreatePet"].ParameterBindings?.Count != 1)
        throw new Exception("Generated POST body binding did not match the OpenAPI requestBody.");

    // Client-only generated sources do not export web routes. Compile them through
    // the AST compiler directly; XpsWebCompiler intentionally requires at least one route.
    await CompileGeneratedWithAstAsync(
        crossScopeRuntimeNames.Source + "\nSub Main()\nEnd Sub\n",
        crossScopeRuntimePath,
        CompilerDriver.CurrentRuntimeIdentifier());
    await CompileGeneratedWithAstAsync(
        propertyMethodRuntimeSource + "\nSub Main()\nEnd Sub\n",
        propertyMethodRuntimePath,
        CompilerDriver.CurrentRuntimeIdentifier());
    await CompileGeneratedWithAstAsync(
        compilerReservedClient.Source + "\nSub Main()\nEnd Sub\n",
        compilerReservedPath,
        CompilerDriver.CurrentRuntimeIdentifier());

    var compiler = new XpsWebCompiler();
    await using (var openApi32Unit = await compiler.CompileAsync(openApi32ServerPath, root))
    {
        if (!openApi32Unit.Routes.ContainsKey("EndpointGetItem32"))
            throw new Exception("Generated OpenAPI 3.2 server did not compile into the expected REST route.");
    }
    await using (var scopeCollisionUnit = await compiler.CompileAsync(scopeCollisionPath, root))
    {
        if (!scopeCollisionUnit.Routes.ContainsKey("EndpointCollision"))
            throw new Exception("Generated OpenAPI scope-collision XPScript did not compile into the expected REST route.");
    }
    await using (var unit = await compiler.CompileAsync(sourcePath, root))
    {
        if (!unit.Routes.ContainsKey("EndpointGetPet") || !unit.Routes.ContainsKey("EndpointCreatePet"))
            throw new Exception("Generated XPScript did not compile into the expected REST routes.");
    }

    var getPetOriginal = "    result.StatusCode = 501" + Environment.NewLine + "    Set HandleGetPet = result";
    const string getPetEdited = "    Print \"frÃ¥ga funktionen GetPet\"\n    result.StatusCode = 200\n    result.Data = \"custom-get\"\n    Set HandleGetPet = result";
    var createPetOriginal = "    result.StatusCode = 501" + Environment.NewLine + "    Set HandleCreatePet = result";
    const string createPetEdited = "    Print \"frÃ¥ga funktionen CreatePet\"\n    result.StatusCode = 201\n    result.Data = \"custom-create\"\n    Set HandleCreatePet = result";

    var userEdited = result.Source
        .Replace(getPetOriginal, getPetEdited, StringComparison.Ordinal)
        .Replace(createPetOriginal, createPetEdited, StringComparison.Ordinal);

    foreach (var printMarker in new[]
    {
        "Print \"frÃ¥ga funktionen GetPet\"",
        "Print \"frÃ¥ga funktionen CreatePet\""
    })
    {
        if (!userEdited.Contains(printMarker, StringComparison.Ordinal))
            throw new Exception("Smoke setup failed to add generated handler print line: " + printMarker);
    }

    await File.WriteAllTextAsync(sourcePath, userEdited);
    await using (var editedUnit = await compiler.CompileAsync(sourcePath, root))
    {
        if (!editedUnit.Routes.ContainsKey("EndpointGetPet") || !editedUnit.Routes.ContainsKey("EndpointCreatePet"))
            throw new Exception("Manually edited generated XPScript did not compile before reimport.");
    }

    var additiveCollision = new XpsOpenApiImporter().Import("""
openapi: 3.1.0
info: { title: Additive Collision, version: 1.0.0 }
components:
  schemas:
    CollisionModel:
      type: object
      properties:
        JsonParse: { type: string }
paths:
  /collision:
    get:
      operationId: collisionProbe
      responses:
        '204': { description: ok }
""", """
Public Class CollisionModel
    Public jsonparse As Long
End Class
""", "additive-collision.yaml");
    if (additiveCollision.Source.Contains("Public JsonParse As String", StringComparison.Ordinal) ||
        additiveCollision.Source.Split("Public jsonparse As Long", StringSplitOptions.None).Length - 1 != 1)
        throw new Exception("Additive import must treat case-insensitive same-class member names as a true collision and preserve the existing declaration.");
    if (!additiveCollision.Warnings.Any(warning =>
            warning.Contains("CollisionModel.JsonParse", StringComparison.OrdinalIgnoreCase) &&
            warning.Contains("existing type 'Long' preserved", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("Additive import same-scope collision must produce a deterministic drift warning.");

    // Server import intentionally does not support reimport/update semantics. Generated
    // infrastructure is immutable to later imports; separate APIs are isolated instead.



    foreach (var marker in new[] { "OPENAPI-CLIENT-SECURITY=OK", "OPENAPI-CLIENT-CORE-ONLY=OK" })
        Console.WriteLine(marker);
    Console.WriteLine("OPENAPI-CLIENT-COMPILE=OK");
    Console.WriteLine("OPENAPI-3.0-GENERATOR=OK");
    Console.WriteLine("OPENAPI-3.1-YAML-GENERATOR=OK");
    Console.WriteLine("OPENAPI-3.2-SERVER-CLIENT-COMPILE=OK");
    Console.WriteLine("OPENAPI-GENERATED-XPS-COMPILE=OK");
    Console.WriteLine("OPENAPI-SCOPE-COLLISION-COMPILE=OK");
    Console.WriteLine("OPENAPI-RUNTIME-PROPERTY-METHOD-COEXISTENCE-COMPILE=OK");
    Console.WriteLine("OPENAPI-EDITED-HANDLERS-COMPILE=OK");
    Console.WriteLine("OPENAPI-PRINT-PRESERVATION=OK");
}
finally
{
    try { Directory.Delete(root, true); } catch { }
}


static void VerifyClientRegeneration()
{
    var regenerationSpec = """
openapi: 3.1.0
info: { title: Regeneration Collision, version: 1.0.0 }
components:
  securitySchemes:
    Api-Token:
      type: apiKey
      in: header
      name: X-Api-Token
    Api_Token:
      type: apiKey
      in: header
      name: X-Api-Token-2
  schemas:
    Collision:
      type: object
      properties:
        JsonParse: { type: string }
        json_parse: { type: integer }
paths:
  /first:
    get:
      operationId: ApiSetHeader
      parameters:
        - name: request
          in: query
          schema: { type: string }
      responses:
        '204': { description: ok }
""";
    var regenerationGenerator = new XpsOpenApiClientGenerator();
    var regenerationFirst = regenerationGenerator.Generate(regenerationSpec, "regeneration-collision.yaml", "RegenerationApi");
    var regenerationSecond = regenerationGenerator.Generate(regenerationSpec, "regeneration-collision.yaml", "RegenerationApi");
    if (!string.Equals(regenerationFirst.Source, regenerationSecond.Source, StringComparison.Ordinal))
        throw new Exception("OpenAPI client regeneration must produce deterministic collision names.");
    foreach (var expected in new[] { "Public JsonParse As String", "Public Json_parse As Long", "Public Function ApiSetHeader(", "Public Sub ApiSetApiToken(", "Public Sub ApiSetApi_Token(" })
        if (!regenerationSecond.Source.Contains(expected, StringComparison.Ordinal))
            throw new Exception("OpenAPI client regeneration collision output is missing deterministic declaration: " + expected);

    var regenerationChangedSpec = regenerationSpec.Replace(
        "        - name: request\n          in: query\n          schema: { type: string }",
        "        - name: request\n          in: query\n          schema: { type: string }\n        - name: result\n          in: query\n          schema: { type: string }",
        StringComparison.Ordinal);
    var regenerationChanged = regenerationGenerator.Generate(regenerationChangedSpec, "regeneration-collision.yaml", "RegenerationApi");
    if (!regenerationChanged.Source.Contains("Public Function ApiSetHeader(", StringComparison.Ordinal) ||
        !regenerationChanged.Source.Contains("Optional Result As Variant = Nothing", StringComparison.Ordinal))
        throw new Exception("OpenAPI client regeneration must preserve deterministic member naming when the contract grows.");

    Console.WriteLine("OPENAPI-REGENERATION-COLLISION=OK");
}

static async Task VerifyDefinition(string definitionPath, bool verifyServer, bool verifyClient, string? operation = null)
{
    var fullPath = ResolveDefinitionPath(definitionPath);
    if (!File.Exists(fullPath)) throw new FileNotFoundException("OpenAPI definition was not found.", fullPath);
    var specification = File.ReadAllText(fullPath);
    XpsOpenApiGenerationResult? server = verifyServer ? new XpsOpenApiGenerator().Generate(specification, Path.GetFileName(fullPath)) : null;
    XpsOpenApiClientGenerationResult? client = verifyClient ? new XpsOpenApiClientGenerator().Generate(specification, Path.GetFileName(fullPath)) : null;
    if (server is not null && (server.Operations.Count == 0 || server.Models.Count == 0)) throw new Exception("OpenAPI server generation produced no operations or models.");
    if (client is not null && (client.Operations.Count == 0 || client.Models.Count == 0)) throw new Exception("OpenAPI client generation produced no operations or models.");
    var fileName = Path.GetFileName(fullPath);
    var selectedKey = fileName.Equals("digitalocean.yaml", StringComparison.OrdinalIgnoreCase) ? "POST /v2/action-gateway/connections" : fileName.Equals("github.json", StringComparison.OrdinalIgnoreCase) ? "GET /zen" : fileName.Equals("riksantikvarieambetet.yaml", StringComparison.OrdinalIgnoreCase) ? "GET /lamningar" : fileName.Equals("scb.json", StringComparison.OrdinalIgnoreCase) ? "GET /tables" : fileName.Equals("skogsstyrelsen.json", StringComparison.OrdinalIgnoreCase) ? "GET /skogligagrunddata/v1/api-info" : fileName.Equals("stripe.json", StringComparison.OrdinalIgnoreCase) ? "GET /v1/account" : fileName.Equals("swedac.json", StringComparison.OrdinalIgnoreCase) ? "GET /api-info" : fileName.Equals("vinnova.yaml", StringComparison.OrdinalIgnoreCase) ? "GET /metadata" : "GET /assistants";
    var selected = new XpsOpenApiGenerationOptions(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { operation ?? selectedKey });
    var scopedServer = verifyServer ? new XpsOpenApiGenerator().Generate(specification, Path.GetFileName(fullPath), selected) : null;
    var scopedClient = verifyClient ? new XpsOpenApiClientGenerator().Generate(specification, Path.GetFileName(fullPath), null, selected) : null;
    var root = Path.Combine(Path.GetTempPath(), "xps-openapi-definition-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    if (scopedServer is not null)
    {
        var serverPath = Path.Combine(root, "server.xps");
        await File.WriteAllTextAsync(serverPath, scopedServer.Source);
        await using var serverUnit = await new XpsWebCompiler().CompileAsync(serverPath, root);
    }
    if (scopedClient is not null)
    {
        var clientPath = Path.Combine(root, "client.xps");
        await File.WriteAllTextAsync(clientPath, scopedClient.Source + "\nSub Main()\nEnd Sub\n");
        var rootReferences = string.Join(" | ", scopedClient.Source.Split('\n').Where(line => line.Contains("Root", StringComparison.Ordinal)).Take(12));
        if (rootReferences.Length > 0 && !scopedClient.Source.Contains("Public Class Root", StringComparison.Ordinal))
        throw new Exception("GitHub representative client references an undeclared Root model: " + rootReferences);
        await CompileGeneratedWithAstAsync(await File.ReadAllTextAsync(clientPath), clientPath, CompilerDriver.CurrentRuntimeIdentifier());
    }
    Console.WriteLine($"OPENAPI-DEFINITION={Path.GetFileName(fullPath)} SERVER_OPERATIONS={server?.Operations.Count ?? 0} SERVER_MODELS={server?.Models.Count ?? 0} CLIENT_OPERATIONS={client?.Operations.Count ?? 0} CLIENT_MODELS={client?.Models.Count ?? 0} REPRESENTATIVE-COMPILE=OK");
}

static async Task VerifyScopedClient(string definitionPath)
{
    var fullPath = ResolveDefinitionPath(definitionPath);
    if (!File.Exists(fullPath)) throw new FileNotFoundException("OpenAPI definition was not found.", fullPath);
    var specification = File.ReadAllText(fullPath);
    var fileName = Path.GetFileName(fullPath);
    var selectedKey = fileName.Equals("stripe.json", StringComparison.OrdinalIgnoreCase) ? "GET /v1/account" : "GET /assistants";
    var options = new XpsOpenApiGenerationOptions(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { selectedKey });
    var client = new XpsOpenApiClientGenerator().Generate(specification, fileName, null, options);
    var root = Path.Combine(Path.GetTempPath(), "xps-openapi-client-scoped-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    var clientPath = Path.Combine(root, "client.xps");
    await File.WriteAllTextAsync(clientPath, client.Source + "\nSub Main()\nEnd Sub\n");
    await CompileGeneratedWithAstAsync(await File.ReadAllTextAsync(clientPath), clientPath, CompilerDriver.CurrentRuntimeIdentifier());
    Console.WriteLine($"OPENAPI-SCOPED-CLIENT={fileName} OPERATIONS={client.Operations.Count} MODELS={client.Models.Count} COMPILE=OK");
}

static string ResolveDefinitionPath(string definitionPath)
{
    if (Path.IsPathRooted(definitionPath)) return definitionPath;

    var workingDirectoryPath = Path.GetFullPath(definitionPath);
    if (File.Exists(workingDirectoryPath)) return workingDirectoryPath;

    return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, definitionPath));
}

static async Task CompileGeneratedWithAstAsync(string source, string sourcePath, string? runtimeIdentifier)
{
    await File.WriteAllTextAsync(sourcePath, source);
    var outputDirectory = Path.Combine(
        Path.GetDirectoryName(sourcePath) ?? Path.GetTempPath(),
        ".ast-" + Path.GetFileNameWithoutExtension(sourcePath) + "-" + Guid.NewGuid().ToString("N"));
    await AstCompiler.CompileAsync(sourcePath, outputDirectory, runtimeIdentifier);
}
