using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Library;
using Windows.Storage;

namespace Kvarta.Core.Platform
{
    /// <summary>Text files in one folder of the app's local storage.</summary>
    public sealed class LocalFiles : IFileStore
    {
        private readonly string _folder;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1);

        public LocalFiles(string folder)
        {
            _folder = folder;
        }

        public async Task<string> ReadAsync(string name)
        {
            await _gate.WaitAsync();
            try
            {
                var folder = await OpenAsync();
                var file = await folder.GetFileAsync(name);
                return await FileIO.ReadTextAsync(file);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task WriteAsync(string name, string text)
        {
            await _gate.WaitAsync();
            try
            {
                var folder = await OpenAsync();
                var file = await folder.CreateFileAsync(name, CreationCollisionOption.ReplaceExisting);
                await FileIO.WriteTextAsync(file, text);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task ClearAsync()
        {
            await _gate.WaitAsync();
            try
            {
                await (await OpenAsync()).DeleteAsync();
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<StorageFolder> OpenAsync()
        {
            return await ApplicationData.Current.LocalFolder
                .CreateFolderAsync(_folder, CreationCollisionOption.OpenIfExists);
        }
    }
}
