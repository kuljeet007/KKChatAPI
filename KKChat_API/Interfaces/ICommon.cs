using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using KKChat_API.Models;
using KKChat_API.Models.Masters;
using Microsoft.Extensions.Configuration;

namespace KKChat_API.Interfaces
{
    public interface ICommon
    {
        //Task<mEventMaster> GetById(decimal Id);
        //Task<List<mMaster>> ListAll(string UserId);
        //Task<decimal> Insert_Update(decimal? id, mEventMaster item);
        Task<int> Delete(decimal Id, string sTableName_="");
        Task<decimal> Count(string search);
    }
}
