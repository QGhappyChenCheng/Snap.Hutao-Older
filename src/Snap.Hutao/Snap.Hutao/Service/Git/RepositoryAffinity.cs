// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Core;
using Snap.Hutao.Core.IO.Hashing;
using Snap.Hutao.Core.Setting;
using Snap.Hutao.Web.Hutao;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Windows.Storage;

namespace Snap.Hutao.Service.Git;

internal static class RepositoryAffinity
{
    private const string ContainerName = "RepositoryAffinity";

    private static readonly Lock SyncRoot = new();

    [field: MaybeNull]
    private static ApplicationDataContainer PackagedRepositoryContainer
    {
        get => field ??= ApplicationData.Current.LocalSettings.CreateContainer(ContainerName, ApplicationDataCreateDisposition.Always);
    }

    public static ImmutableArray<GitRepository> Sort(ImmutableArray<GitRepository> repositories)
    {
        lock (SyncRoot)
        {
            int[] counts = new int[repositories.Length];
            for (int i = 0; i < repositories.Length; i++)
            {
                GitRepository repository = repositories[i];
                string key = Hash.ToHexString(HashAlgorithmName.SHA256, repository.HttpsUrl.OriginalString.ToUpperInvariant());
                if (!HutaoRuntime.IsPackaged)
                {
                    counts[i] = PortableLocalSettings.GetContainerInt32(ContainerName, repository.Name, key);
                }
                else
                {
                    ApplicationDataContainer container = PackagedRepositoryContainer.CreateContainer(repository.Name, ApplicationDataCreateDisposition.Always);
                    counts[i] = container.Values[key] is int c ? c : 0;
                }
            }

            Array.Sort(counts, ImmutableCollectionsMarshal.AsArray(repositories));
            return repositories;
        }
    }

    public static void IncreaseFailure(GitRepository repository)
    {
        IncreaseFailure(repository.Name, repository.HttpsUrl.OriginalString);
    }

    public static void IncreaseFailure(string name, string url)
    {
        lock (SyncRoot)
        {
            string key = Hash.ToHexString(HashAlgorithmName.SHA256, url.ToUpperInvariant());
            if (!HutaoRuntime.IsPackaged)
            {
                int current = PortableLocalSettings.GetContainerInt32(ContainerName, name, key);
                PortableLocalSettings.SetContainerInt32(ContainerName, name, key, unchecked(current + 1));
                return;
            }

            ApplicationDataContainer container = PackagedRepositoryContainer.CreateContainer(name, ApplicationDataCreateDisposition.Always);
            object box = container.Values[key];
            container.Values[key] = box is int count ? unchecked(count + 1) : 1;
        }
    }

    public static void DecreaseFailure(GitRepository repository)
    {
        DecreaseFailure(repository.Name, repository.HttpsUrl.OriginalString);
    }

    public static void DecreaseFailure(string name, string url)
    {
        lock (SyncRoot)
        {
            string key = Hash.ToHexString(HashAlgorithmName.SHA256, url.ToUpperInvariant());
            if (!HutaoRuntime.IsPackaged)
            {
                int current = PortableLocalSettings.GetContainerInt32(ContainerName, name, key);
                PortableLocalSettings.SetContainerInt32(ContainerName, name, key, unchecked(current - 1));
                return;
            }

            ApplicationDataContainer container = PackagedRepositoryContainer.CreateContainer(name, ApplicationDataCreateDisposition.Always);
            object box = container.Values[key];
            container.Values[key] = box is int count ? unchecked(count - 1) : 0;
        }
    }
}