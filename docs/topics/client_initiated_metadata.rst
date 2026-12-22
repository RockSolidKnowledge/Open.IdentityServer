Client Initiated Metadata Documents
==================================

Client Initiated Metadata Documents (CIMD) let a client identify itself with an
HTTPS URL that points to a JSON metadata document. When Open.IdentityServer
receives that URL as the OAuth ``client_id``, it validates the reference,
retrieves the document, and uses its metadata to create the client configuration.

This implementation follows the current
`OAuth Client ID Metadata Document draft <https://datatracker.ietf.org/doc/draft-ietf-oauth-client-id-metadata-document/>`_.

Enable CIMD
-----------

Register the CIMD store and configure a trust policy. The simple trust validator
matches exact URLs, or path prefixes when a configured URL ends with ``/``.
It does not support wildcards.

.. code-block:: csharp

   services.AddIdentityServer()
       .AddClientInitiatedMetadataDocumentStore()
       .AddSimpleClientInitiatedMetadataDocumentReferenceTrustValidator(options =>
       {
           options.MatchingUris =
           [
               "https://clients.example.com/"
           ];
           options.AllowDiscovery = true;
       });

With the default ``PermitWhen.Matched`` setting, references must match one of
the configured URLs. Configure a narrow allowlist of metadata document hosts
and paths appropriate for your deployment.

Publish a client metadata document
----------------------------------

Host the JSON document at the URL the client will use as its ``client_id``.
The document's ``client_id`` value must exactly match that URL.

.. code-block:: json

   {
     "client_id": "https://clients.example.com/apps/example.json",
     "client_name": "Example App",
     "redirect_uris": [
       "https://app.example.com/signin-oidc"
     ],
     "grant_types": [
       "authorization_code"
     ],
     "response_types": [
       "code"
     ],
     "token_endpoint_auth_method": "none",
     "scope": "openid profile"
   }

Use the metadata URL as the ``client_id`` in the authorization request. For
example:

.. code-block:: text

   /connect/authorize?client_id=https%3A%2F%2Fclients.example.com%2Fapps%2Fexample.json&response_type=code&redirect_uri=https%3A%2F%2Fapp.example.com%2Fsignin-oidc&scope=openid%20profile

Reference requirements and fetching
-----------------------------------

A CIMD reference must use HTTPS, include a path, and must not contain user
information, dot or dot-dot path segments, or a fragment. Query components are
disallowed by default; they can be permitted with
``IdentityServerOptions.ClientInitiatedMetadataDocuments.AllowQueryArguments``.

The server fetches the document with HTTP GET. Automatic redirects are disabled.
By default, the HTTP client has a 10-second timeout and a 64 KB response limit;
the HTTP client can be customized when registering the CIMD store.

Caching
-------

The server honors a response's ``Cache-Control: max-age`` value, subject to
configured minimum and maximum cache durations. The defaults are 30 seconds
minimum, 15 minutes maximum, and 60 seconds when the response provides no
cache duration. A ``Cache-Control: no-store`` response is not cached.


There's already an `AllowDiscovery` option on `ClientInitiatedMetadataDocumentOptions`. Use that for the discovery flag instead of the `Enabled` property I suggested. The discovery generator should check `Options.ClientInitiatedMetadataDocuments.AllowDiscovery`. Here is a draft options page, `docs/reference/cimd_options.rst`, to link from the Reference toctree in `docs/index.rst`.

Options
------------------------------------------------------

.. code-block:: csharp

   services.AddIdentityServer(options =>
   {
       options.ClientInitiatedMetadataDocuments.AllowQueryArguments = false;
       options.ClientInitiatedMetadataDocuments.AllowDiscovery = true;
       options.ClientInitiatedMetadataDocuments.Caching =
           new ClientInitiatedMetadataDocumentOptions.CachingOptions(
               Minimum: TimeSpan.FromSeconds(30),
               Maximum: TimeSpan.FromMinutes(15),
               Default: TimeSpan.FromSeconds(60));
   })
   .AddClientInitiatedMetadataDocumentStore();

``AllowQueryArguments``
    Default: ``false``. Whether a metadata document URL may contain a query
    string. The draft specification says URLs SHOULD NOT contain one, so only
    enable this if you need it.

``AllowDiscovery``
    Default: ``false``. When ``true``, the discovery document advertises
    ``client_id_metadata_document_supported``. Enabling it does not turn CIMD on;
    that requires ``AddClientInitiatedMetadataDocumentStore``.

``Caching``
    Controls how long a retrieved document is cached, using three values:

    ========= ========== ===================================================
    Value     Default    Meaning
    ========= ========== ===================================================
    Minimum   30 seconds Lower bound applied to the server-recommended age
    Maximum   15 minutes Upper bound applied to the server-recommended age
    Default   60 seconds Used when the response gives no cache duration
    ========= ========== ===================================================

    The ``Cache-Control: max-age`` value is used when present, clamped to the
    minimum and maximum. ``no-store`` responses are not cached.

HTTP client options
-------------------

``AddClientInitiatedMetadataDocumentStore`` accepts an optional
``Action<HttpClient>``. The default sets a 64 KB response limit
(``MaxResponseContentBufferSize``) and a 10-second ``Timeout``. Supplying your
own delegate replaces these defaults, so set them again if you still want them.

.. code-block:: csharp

   .AddClientInitiatedMetadataDocumentStore(client =>
   {
       client.MaxResponseContentBufferSize = 32 * 1024;
       client.Timeout = TimeSpan.FromSeconds(5);
   });

Automatic redirects are always disabled.

Simple trust validator options
-----------------------

``AddSimpleClientInitiatedMetadataDocumentReferenceTrustValidator`` accepts an
``Action`` or an ``IConfiguration`` section that binds to
``SimpleClientInitiatedMetadataDocumentReferencePathTrustValidatorOptions``.

``MatchingUris``
    Default: empty. The list of URLs to match against. A value that ends with
    ``/`` matches that path and everything below it. Any other value must match
    exactly. Scheme, host and port are compared case-insensitively, and paths
    are case-sensitive. Wildcards, query strings and fragments are rejected with
    an ``ArgumentException``.

``Permit``
    Default: ``PermitWhen.Matched``.

    ``Matched``
        A reference is trusted if it matches at least one entry.
    ``NotMatched``
        A reference is trusted if it matches no entries. This makes
        ``MatchingUris`` a deny list, so it exposes the server to requests to
        arbitrary hosts. Avoid it in production.

With the default options, no references are trusted.

.. code-block:: json

   {
     "CimdTrust": {
       "Permit": "Matched",
       "MatchingUris": [ "https://clients.example.com/registered/" ]
     }
   }

.. code-block:: csharp

   .AddSimpleClientInitiatedMetadataDocumentReferenceTrustValidator(
       configuration.GetSection("CimdTrust"));
```

Creating a custom reference trust validator
-------------------------------------------

The built-in path-based trust validator may not fit every deployment. To apply
your own trust policy, implement
``IClientMetadataDocumentReferenceTrustValidator``. Its ``IsTrusted`` method
receives the parsed metadata reference and returns whether the server should
retrieve metadata from it.

For example, this validator trusts references under a specific HTTPS host and
path:

.. code-block:: csharp

   using System;
   using System.Threading.Tasks;
   using Open.IdentityServer.Validation;

   public sealed class ExampleClientMetadataTrustValidator
       : IClientMetadataDocumentReferenceTrustValidator
   {
       public ValueTask<bool> IsTrusted(Uri reference)
       {
           bool trusted =
               reference.Scheme == Uri.UriSchemeHttps &&
               reference.Host.Equals(
                   "clients.example.com",
                   StringComparison.OrdinalIgnoreCase) &&
               reference.Port == 443 &&
               reference.AbsolutePath.StartsWith(
                   "/registered-clients/",
                   StringComparison.Ordinal);

           return ValueTask.FromResult(trusted);
       }
   }

Register your validator after enabling the CIMD store:

.. code-block:: csharp

   services.AddIdentityServer()
       .AddClientInitiatedMetadataDocumentStore();

   services.AddSingleton<
       IClientMetadataDocumentReferenceTrustValidator,
       ExampleClientMetadataTrustValidator>();

The custom trust validator controls which otherwise-valid metadata URLs are
trusted. Keep the policy restrictive: only allow hosts and paths that you
intend to serve client metadata from. Do not use a trust-all policy in
production.

.. note::

   ``AddSimpleClientInitiatedMetadataDocumentReferenceTrustValidator`` registers
   the built-in trust validator. When using your own implementation, register
   it instead. The current default reference validator takes one trust
   validator from dependency injection, so registering multiple implementations
   does not combine their decisions.