using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WegMotor.Domain;

namespace WegMotor
{
    [CreateAssetMenu(menuName = "WEG Motor AR/Catálogo")]
    public sealed class MotorCatalog : ScriptableObject, IMotorRepository, IMotorIdentificationService
    {
        [Serializable] sealed class Collection { public MotorProfile[] profiles; }
        [SerializeField] TextAsset catalog;
        readonly List<MotorProfile> profiles = new List<MotorProfile>();
        readonly HashSet<string> bundledIds = new HashSet<string>();
        readonly MotorDataValidator validator = new MotorDataValidator();
        public IReadOnlyList<MotorProfile> Profiles => profiles;

        public void Load()
        {
            profiles.Clear();
            bundledIds.Clear();
            var json = catalog ? catalog : Resources.Load<TextAsset>("Catalogo/Motores");
            foreach (var profile in JsonUtility.FromJson<Collection>(json.text).profiles)
                if (validator.TryValidate(profile, out var error))
                {
                    profiles.Add(profile);
                    bundledIds.Add(profile.id);
                }
                else Debug.LogError(error);
        }

        public MotorProfile Find(string id) => profiles.Find(p => p.id == id);
        public MotorProfile Resolve(string marker) => Find(marker);

        public bool TryImport(string json, out MotorProfile profile, out string message)
        {
            profile = null;
            if (string.IsNullOrWhiteSpace(json) || json.Length > 32768)
            {
                message = "Informe um perfil JSON de até 32 mil caracteres.";
                return false;
            }
            try { profile = JsonUtility.FromJson<MotorProfile>(json); }
            catch (ArgumentException) { message = "JSON de perfil inválido."; return false; }

            if (!validator.TryValidate(profile, out message)) return false;
            if (Find(profile.id) != null)
            {
                message = "Já existe um perfil com este identificador.";
                return false;
            }
            profiles.Add(profile);
            message = "Perfil importado.";
            return true;
        }

        public string SaveImportedProfiles()
        {
            string temporary = ImportPath + ".tmp";
            try
            {
                var imported = profiles.FindAll(p => !bundledIds.Contains(p.id));
                File.WriteAllText(temporary, JsonUtility.ToJson(new Collection { profiles = imported.ToArray() }));
                if (File.Exists(ImportPath)) File.Replace(temporary, ImportPath, null);
                else File.Move(temporary, ImportPath);
                return "Perfil importado e salvo neste dispositivo.";
            }
            catch (IOException) { return "Perfil importado nesta sessão. Falha ao salvar no dispositivo."; }
            catch (UnauthorizedAccessException) { return "Perfil importado nesta sessão. Falha ao salvar no dispositivo."; }
            catch (PlatformNotSupportedException) { return "Perfil importado nesta sessão. Falha ao salvar no dispositivo."; }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        public void RestoreImportedProfiles()
        {
            try
            {
                if (!File.Exists(ImportPath) || new FileInfo(ImportPath).Length > 1024 * 1024) return;
                var saved = JsonUtility.FromJson<Collection>(File.ReadAllText(ImportPath));
                if (saved?.profiles == null) return;
                foreach (var profile in saved.profiles)
                    if (validator.TryValidate(profile, out _) && Find(profile.id) == null) profiles.Add(profile);
            }
            catch (IOException) { Debug.LogWarning("Falha ao ler perfis locais."); }
            catch (ArgumentException) { Debug.LogWarning("Catálogo local inválido."); }
            catch (UnauthorizedAccessException) { Debug.LogWarning("Catálogo local inacessível."); }
        }

        static string ImportPath => Path.Combine(Application.persistentDataPath, "motor-profiles.json");
    }
}
