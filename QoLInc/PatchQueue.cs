using System.Collections.Generic;

namespace QoLInc
{
    internal class PatchQueue
    {
        // Native support ID -> native update ID. Zero means waiting for bugs.
        private Dictionary<uint, uint> jobs = new Dictionary<uint, uint>();
        private readonly Dictionary<SoftwareProduct, SupportWork> support =
            new Dictionary<SoftwareProduct, SupportWork>();

        public void Save(WriteDictionary data)
        {
            data["AutoPatches"] = new Dictionary<uint, uint>(jobs);
        }

        public void Load(WriteDictionary data)
        {
            support.Clear();
            jobs = new Dictionary<uint, uint>(data.Get("AutoPatches", new Dictionary<uint, uint>()));
        }

        private static bool Independent(WorkItem item)
        {
            return !item.Done && !item.AutoDev && item.contract == null && item.NetworkDeal == null &&
                item.ActiveDeal == null && item.CompanyWorker == null;
        }

        public void Refresh(Company company)
        {
            support.Clear();
            foreach (WorkItem item in company.WorkItems)
            {
                SupportWork task = item as SupportWork;
                if (task == null || !Independent(task))
                    continue;
                SoftwareProduct product = task.TargetProduct;
                if (product != null && !product.IsMock && !product.Archived && !product.PlayerArchived &&
                    product.DevCompany == company)
                    support[product] = task;
            }
            // A manager can handle updates without managing the support task.
            foreach (WorkItem item in company.WorkItems)
            {
                AutoDevWorkItem manager = item as AutoDevWorkItem;
                if (manager == null || manager.Done || !manager.Updates)
                    continue;
                foreach (SoftwareProduct product in manager.PastReleases)
                    support.Remove(product);
                foreach (SoftwareProduct product in manager.PreviousSoftware)
                    support.Remove(product);
            }
        }

        public SupportWork SupportFor(SoftwareProduct product)
        {
            SupportWork task;
            return product != null && support.TryGetValue(product, out task) ? task : null;
        }

        public bool Available(SoftwareProduct product)
        {
            return SupportFor(product) != null;
        }

        public bool Enabled(SoftwareProduct product)
        {
            return Available(product) && jobs.ContainsKey(support[product].ID);
        }

        public void SetEnabled(SoftwareProduct product, bool enabled)
        {
            if (!Available(product) || enabled == Enabled(product))
                return;
            uint id = support[product].ID;
            if (enabled)
                jobs.Add(id, 0);
            else
                jobs.Remove(id);
        }

        public void Tick(Company company)
        {
            if (jobs.Count == 0)
                return;
            Refresh(company);
            // Starting and releasing updates both mutate the company's work set.
            // Rebuild only from live support tasks so cancelled jobs stay gone.
            Dictionary<uint, uint> next = new Dictionary<uint, uint>();
            foreach (SupportWork task in support.Values)
            {
                uint id;
                if (!jobs.TryGetValue(task.ID, out id))
                    continue;
                SoftwareProduct product = task.TargetProduct;
                SoftwareUpdate patch = FindUpdate(company, product);
                if (id != 0 && (patch == null || patch.ID != id || !Independent(patch) ||
                    !patch.FixBugs || patch.Features.Length != 0))
                    continue; // Cancelled, released manually or taken over. Never adopt another update.

                if (task.Enabled && !task.Paused && task.DevTeams.Count != 0)
                {
                    if (patch == null && product.FixableBugs > 0)
                        id = Start(company, task);
                    else if (id != 0 && patch.Enabled && !patch.Paused && patch.HasFinished &&
                        !patch.DoBugs() && patch.FixedBugs >= 1 && product.FixableBugs > 0)
                    {
                        // HasFinished only covers tech work. It starts true on a bug-only patch.
                        patch.Finish();
                        id = 0;
                    }
                }
                next.Add(task.ID, id);
            }
            jobs = next;
        }

        internal static SoftwareUpdate FindUpdate(Company company, SoftwareProduct product)
        {
            foreach (WorkItem item in company.WorkItems)
            {
                SoftwareUpdate update = item as SoftwareUpdate;
                if (update != null && !update.Done && update.Target == product)
                    return update;
            }
            return null;
        }

        private static uint Start(Company company, SupportWork task)
        {
            SoftwareUpdate patch = new SoftwareUpdate(task.TargetProduct, true, null,
                new Dictionary<string, SoftwareProduct>(), null, -1, 0, null);
            patch.AddDevTeams(task.DevTeams);
            company.AddWorkItem(patch);
            patch.CheckCompetency();
            return patch.ID;
        }
    }
}
