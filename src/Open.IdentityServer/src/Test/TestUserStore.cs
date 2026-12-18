// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Modified by Rock Solid Knowledge Ltd. Copyright in modifications 2026, Rock Solid Knowledge Ltd.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System;
using Open.IdentityServer.Utility;

namespace Open.IdentityServer.Test;

/// <summary>
/// Store for test users
/// </summary>
public class TestUserStore
{
    private readonly List<TestUser> _users;

    /// <summary>
    /// Initializes a new instance of the <see cref="TestUserStore"/> class.
    /// </summary>
    /// <param name="users">The users.</param>
    public TestUserStore(List<TestUser> users)
    {
        _users = users;
    }

    /// <summary>
    /// Validates the credentials.
    /// </summary>
    /// <param name="username">The username.</param>
    /// <param name="password">The password.</param>
    /// <returns><see langword="true"/> if a user with the specified <paramref name="username"/> exists and the <paramref name="password"/> matches; otherwise, <see langword="false"/>.</returns>
    public bool ValidateCredentials(string username, string password)
    {
        var user = FindByUsername(username);

        if (user != null)
        {
            if (string.IsNullOrWhiteSpace(user.Password) && string.IsNullOrWhiteSpace(password))
            {
                return true;
            }

            return user.Password.Equals(password);
        }

        return false;
    }

    /// <summary>
    /// Finds the user by subject identifier.
    /// </summary>
    /// <param name="subjectId">The subject identifier.</param>
    /// <returns>The <see cref="TestUser"/> with the matching subject identifier, or <see langword="null"/> if not found.</returns>
    public TestUser FindBySubjectId(string subjectId)
    {
        return _users.FirstOrDefault(x => x.SubjectId == subjectId);
    }

    /// <summary>
    /// Finds the user by username.
    /// </summary>
    /// <param name="username">The username.</param>
    /// <returns>The <see cref="TestUser"/> with the matching username (case-insensitive), or <see langword="null"/> if not found.</returns>
    public TestUser FindByUsername(string username)
    {
        return _users.FirstOrDefault(x => x.Username.Equals(username, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Finds the user by external provider.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="userId">The user identifier.</param>
    /// <returns>The <see cref="TestUser"/> registered with the specified <paramref name="provider"/> and <paramref name="userId"/>, or <see langword="null"/> if not found.</returns>
    public TestUser FindByExternalProvider(string provider, string userId)
    {
        return _users.FirstOrDefault(x =>
            x.ProviderName == provider &&
            x.ProviderSubjectId == userId);
    }

    /// <summary>
    /// Automatically provisions a user.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="userId">The user identifier.</param>
    /// <param name="claims">The claims.</param>
    /// <returns>The newly created and stored <see cref="TestUser"/>, provisioned with a unique subject ID and the filtered and mapped <paramref name="claims"/>.</returns>
    public TestUser AutoProvisionUser(string provider, string userId, List<Claim> claims)
    {
        // create a list of claims that we want to transfer into our store
        var filtered = new List<Claim>();

        foreach (var claim in claims)
        {
            // if the external system sends a display name - translate that to the standard OIDC name claim
            if (claim.Type == ClaimTypes.Name)
            {
                filtered.Add(new Claim(JwtClaimTypes.Name, claim.Value));
            }
            // if the JWT handler has an outbound mapping to an OIDC claim use that
            else if (JwtSecurityTokenHandler.DefaultOutboundClaimTypeMap.ContainsKey(claim.Type))
            {
                filtered.Add(new Claim(JwtSecurityTokenHandler.DefaultOutboundClaimTypeMap[claim.Type], claim.Value));
            }
            // copy the claim as-is
            else
            {
                filtered.Add(claim);
            }
        }

        // if no display name was provided, try to construct by first and/or last name
        if (!filtered.Any(x => x.Type == JwtClaimTypes.Name))
        {
            var first = filtered.FirstOrDefault(x => x.Type == JwtClaimTypes.GivenName)?.Value;
            var last = filtered.FirstOrDefault(x => x.Type == JwtClaimTypes.FamilyName)?.Value;
            if (first != null && last != null)
            {
                filtered.Add(new Claim(JwtClaimTypes.Name, first + " " + last));
            }
            else if (first != null)
            {
                filtered.Add(new Claim(JwtClaimTypes.Name, first));
            }
            else if (last != null)
            {
                filtered.Add(new Claim(JwtClaimTypes.Name, last));
            }
        }

        // create a new unique subject id
        var sub = CryptoRandom.CreateUniqueId(format: CryptoRandom.OutputFormat.Hex);

        // check if a display name is available, otherwise fallback to subject id
        var name = filtered.FirstOrDefault(c => c.Type == JwtClaimTypes.Name)?.Value ?? sub;

        // create new user
        var user = new TestUser
        {
            SubjectId = sub,
            Username = name,
            ProviderName = provider,
            ProviderSubjectId = userId,
            Claims = filtered
        };

        // add user to in-memory store
        _users.Add(user);

        return user;
    }


    /// <summary>
    /// Creates a new user
    /// </summary>
    /// <param name="username">The username</param>
    /// <param name="password">The password</param>
    /// <param name="email">The email address</param>
    /// <returns>The newly created <see cref="TestUser"/>.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="username"/> already exists.</exception>
    public TestUser CreateUser(string username, string password, string email = null)
    {
        // check for existing user
        if (_users.Any(x => string.Equals(x.Username, username, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"User with username '{username}' already exists.");
        }

        // create new unique subject id
        var sub = CryptoRandom.CreateUniqueId(format: CryptoRandom.OutputFormat.Hex);

        // add email to claims if provided
        var claims = new List<Claim>();
        if (!string.IsNullOrWhiteSpace(email))
        {
            claims.Add(new Claim(JwtClaimTypes.Email, email));
        }

        // create new user
        var user = new TestUser
        {
            SubjectId = sub,
            Username = username,
            Password = password,
            Claims = claims
        };

        // add user to in-memory store
        _users.Add(user);

        return user;
    }
}