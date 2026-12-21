.. _refCompatibility:

Duende Compatibility
====================

Open.IdentityServer's Entity Framework implementation is designed to be compatible
with the core Duende.IdentityServer database schemas for versions 7.0 through 8.0
(inclusive). This does not guarantee compatibility with schemas for optional Duende 
features such as SAML and User Management. Tables for features not used by Open.IdentityServer 
can generally remain in the database, but their presence does not make those features 
available. For the supported core schema, an existing database can typically be used 
without a schema migration. For feature support and migration guidance, see the
:ref:`Duende migration guide <refMigrateFromDuende>`.

This page describes the read-only compatibility key store, which can read existing
signing keys from the operational store.

Read-only key store
-------------------

The compatibility key store reads signing keys from the ``Keys`` table in the
operational store. It does not create, update, delete, or rotate keys.  If you need 
automatic key rotation, see our KeyRotation component on the 
`identityserver.com products page <https://www.identityserver.com/products>`_.

The store can provide:

* A signing credential selected from the existing keys.
* Validation keys for publishing in the discovery document.

Keys older than the configured maximum lifetime are excluded from both uses. The store
does not delete expired rows from the database.

Prerequisites
-------------

Before registering the compatibility key store:

* Configure the Entity Framework operational store so Open.IdentityServer can access
  the ``Keys`` table.
* If the stored key material is data-protected, configure ASP.NET Core Data Protection
  so Open.IdentityServer can unprotect it. The application must have access to the
  compatible Data Protection key ring and configuration used to protect the key
  material.
* Keep the existing key records available while they are needed for signing or
  validating tokens.

Configuration
-------------

Call ``AddCompatibilityKeyStores`` after configuring the operational store:

.. code-block:: csharp

    services.AddIdentityServer()
        .AddOperationalStore(options =>
        {
            options.ConfigureDbContext = db =>
                db.UseSqlServer(connectionString);
        })
        .AddCompatibilityKeyStores();

Configure the database provider and connection string for your application.

You can customize the key-store options when registering the compatibility store:

.. code-block:: csharp

    services.AddIdentityServer()
        .AddOperationalStore(options =>
        {
            options.ConfigureDbContext = db =>
                db.UseSqlServer(connectionString);
        })
        .AddCompatibilityKeyStores(options =>
        {
            options.MaxLifetime = TimeSpan.FromDays(120);
            options.KeyPropagationTime = TimeSpan.FromDays(7);
            options.SupportedAlgorithms = [ "RS256", "ES256" ];
        });

Set these values to match your key-management and token-validation requirements.
If migrating from Duende, compare them with the key-management settings used by your
existing deployment.

.. note::

    The compatibility store needs the operational store registration to access the
    ``Keys`` table. Without a usable key in that table, it cannot provide a signing
    credential.

Signing-key selection
---------------------

For signing, Open.IdentityServer considers keys marked for signing that are within
``MaxLifetime``. It selects a key for each algorithm in ``SupportedAlgorithms``:

#. If one or more eligible keys are older than ``KeyPropagationTime``, the newest of
   those keys is selected. This gives clients and APIs time to learn about a key before
   it is used to sign tokens.
#. If no eligible key is old enough, the oldest eligible key is selected.
#. If there is no eligible key for an algorithm, the compatibility store provides no
   signing credential for that algorithm.

The ``SupportedAlgorithms`` list is processed in order. When more than one signing
credential store is available, registration order also matters: Open.IdentityServer
checks the stores in order and uses the first one that provides a credential. If you
want the compatibility store to be tried before credentials registered by other
extensions, register it before those extensions.

Validation keys
---------------

The compatibility store publishes all signing keys that are within ``MaxLifetime`` as
validation keys. This lets clients and APIs validate tokens signed by a recently
retired key while that key remains within the configured lifetime.

``SupportedAlgorithms`` controls which algorithms get signing credential stores; it
does not limit the validation keys returned by the compatibility store.

Options
-------

.. list-table::
   :header-rows: 1
   :widths: 25 20 55

   * - Option
     - Default
     - Description
   * - ``MaxLifetime``
     - 90 days
     - Maximum age of a key to include for signing or validation. Older keys are
       ignored but are not removed from the database.
   * - ``KeyPropagationTime``
     - 14 days
     - Minimum age before a key is preferred for signing. If no eligible key has
       reached this age, the oldest eligible key is selected.
   * - ``SupportedAlgorithms``
     - ``[ "RS256" ]``
     - Ordered list of algorithms for which signing credential stores are registered.
       Supported values are ``RS256``, ``RS384``, ``RS512``, ``PS256``, ``PS384``,
       ``PS512``, ``ES256``, ``ES384``, and ``ES512``.

Limitations and migration guidance
----------------------------------

The compatibility key store is intended to help transition from Duende IdentityServer.
It is read-only and does not provide automatic key generation or rotation. Plan a
long-term key-management approach before the keys currently in the database exceed
``MaxLifetime``.

When migrating, retain the database key records and compatible Data Protection
configuration for as long as tokens signed with those keys may need to be validated.
For general key rollover guidance, see :ref:`Cryptography, keys and HTTPS <refCrypto>`.

Troubleshooting
---------------

**No signing credential is available**

Check that the operational store is configured, that the ``Keys`` table contains a
signing key within ``MaxLifetime``, and that its algorithm is included in
``SupportedAlgorithms``. Also check the registration order if another signing
credential store is configured.

**A key cannot be read**

Check that Open.IdentityServer can access and unprotect the stored key material. For
data-protected keys, verify that the application has the compatible Data Protection
key ring and configuration.

**A token signed by a previous key cannot be validated**

Check that the previous key remains in the database and is still within
``MaxLifetime``. Keys older than this limit are not published as validation keys.